from __future__ import annotations

import math
import re
import uuid
from collections.abc import AsyncIterator
from contextlib import asynccontextmanager
from datetime import date, datetime
from decimal import Decimal
from pathlib import Path
from typing import Any

from ctr_loader.ctr_loader_v2 import load_ctr
from ctr_loader.products_registry import PRODUCT_REGISTRY
from fastapi import FastAPI, Query, UploadFile
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import FileResponse
from gap_config import get_settings
from gap_config.settings import Settings
from pricing_engine.pricing_service import run_quote
from pricing_engine.result_summary import single_product_summary

from pricing_api.errors import ApiError, install_error_handlers, not_found
from pricing_api.jobs import Job, JobStore
from pricing_api.models import (
    JobError,
    JobRequest,
    JobStatus,
    JobSubmitted,
    MembersPage,
    ProductInfo,
    ProductsResponse,
    ProductSummaryRow,
    QuoteSummary,
    SnapshotInfo,
    SnapshotsResponse,
    UploadResponse,
    ValidateRequest,
    ValidateResponse,
)
from pricing_api.snapshots import SnapshotRegistry

_SAFE_NAME = re.compile(r"^[A-Za-z0-9][A-Za-z0-9 ._()\-]*$")
_MAX_UPLOAD_BYTES = 100 * 1024 * 1024
_MAX_MEMBERS_PAGE = 1000
_REFERENCE_GROUPS = frozenset({"category", "orb", "scheme"})


def _safe_filename(name: str) -> str:
    candidate = Path(name).name
    if not candidate or not _SAFE_NAME.match(candidate) or ".." in candidate:
        raise ApiError("INVALID_INPUT", "Invalid file name")
    return candidate


def create_app(settings: Settings | None = None) -> FastAPI:
    @asynccontextmanager
    async def _lifespan(app: FastAPI) -> AsyncIterator[None]:
        app.state.settings = settings or get_settings()
        app.state.settings.validate_runtime()
        app.state.registry = SnapshotRegistry(app.state.settings)
        app.state.jobs = JobStore(app.state.settings.pricing_workers)
        app.state.uploads = {}
        app.state.upload_dir = Path(app.state.settings.staging_dir) / "uploads"
        app.state.upload_dir.mkdir(parents=True, exist_ok=True)
        yield
        app.state.jobs.shutdown()

    app = FastAPI(title="GAP Pricing API", version="0.1.0", lifespan=_lifespan)
    app.add_middleware(
        CORSMiddleware,
        allow_origins=["*"],  # restrict to approved origins before deployment
        allow_methods=["*"],
        allow_headers=["*"],
    )
    install_error_handlers(app)

    def _registry(request_app: FastAPI = app) -> SnapshotRegistry:
        return request_app.state.registry  # type: ignore[no-any-return]

    def _jobs() -> JobStore:
        return app.state.jobs  # type: ignore[no-any-return]

    def _resolve_input(input_name: str | None, upload_id: str | None) -> Path:
        if bool(input_name) == bool(upload_id):
            raise ApiError("INVALID_INPUT",
                           "Exactly one of input_name or upload_id is required")
        if upload_id:
            path = app.state.uploads.get(upload_id)
            if path is None:
                raise not_found(f"No upload with id {upload_id}")
            return path
        assert input_name is not None
        name = _safe_filename(input_name)
        path = Path(app.state.settings.input_dir) / name
        if not path.is_file():
            raise ApiError("INVALID_INPUT",
                           f"Input not found: {name}", status=404)
        return path

    @app.get("/health/live")
    def live() -> dict[str, str]:
        return {"status": "ok"}

    @app.get("/health/ready")
    def ready() -> dict[str, Any]:
        detail: dict[str, Any] = {}
        ok = True
        for kind in ("basis", "assumption"):
            try:
                detail[kind] = _registry().resolved_version(kind)
            except ApiError as exc:
                detail[kind] = None
                ok = False
                detail[f"{kind}_error"] = exc.message
        return {"ready": ok, **detail}

    @app.get("/api/v1/snapshots", response_model=SnapshotsResponse)
    def snapshots() -> SnapshotsResponse:
        registry = _registry()
        return SnapshotsResponse(
            basis=SnapshotInfo(versions=registry.versions("basis"),
                               default=registry.configured_default("basis")),
            assumptions=SnapshotInfo(
                versions=registry.versions("assumption"),
                default=registry.configured_default("assumption")),
        )

    def _reference_root() -> Path:
        return Path(app.state.settings.master_data_root)

    @app.get("/api/v1/reference/datasets")
    def reference_datasets() -> dict[str, list[str]]:
        root = _reference_root()
        return {
            group: sorted(p.name for p in (root / group).glob("*.parquet"))
            if (root / group).is_dir() else []
            for group in sorted(_REFERENCE_GROUPS)
        }

    @app.get("/api/v1/reference/{group}/{name}")
    def reference_file(group: str, name: str) -> FileResponse:
        if group not in _REFERENCE_GROUPS:
            raise ApiError("INVALID_INPUT",
                           f"Unknown reference group {group!r}", status=404)
        safe = _safe_filename(name)
        if not safe.endswith(".parquet"):
            raise ApiError("INVALID_INPUT",
                           "Reference datasets are parquet files")
        path = _reference_root() / group / safe
        if not path.is_file():
            raise not_found(f"No reference dataset {group}/{safe}")
        return FileResponse(path, media_type="application/octet-stream",
                            filename=safe)

    @app.get("/api/v1/products", response_model=ProductsResponse)
    def products() -> ProductsResponse:
        return ProductsResponse(products=[
            ProductInfo(key=s.key, display_name=s.display_name,
                        rating_type=s.rating_type,
                        member_source=s.member_source,
                        cover_column=s.cover_column)
            for s in PRODUCT_REGISTRY.values()
        ])

    @app.post("/api/v1/uploads", response_model=UploadResponse, status_code=201)
    async def upload(file: UploadFile) -> UploadResponse:
        name = _safe_filename(file.filename or "upload.ctr")
        upload_id = uuid.uuid4().hex
        target = app.state.upload_dir / f"{upload_id}_{name}"
        size = 0
        with target.open("wb") as out:
            while chunk := await file.read(1 << 20):
                size += len(chunk)
                if size > _MAX_UPLOAD_BYTES:
                    target.unlink(missing_ok=True)
                    raise ApiError("INVALID_INPUT", "Upload exceeds size limit",
                                   status=413)
                out.write(chunk)
        app.state.uploads[upload_id] = target
        return UploadResponse(upload_id=upload_id, input_name=name,
                              size_bytes=size)

    @app.post("/api/v1/quotes/validate", response_model=ValidateResponse)
    def validate(request: ValidateRequest) -> ValidateResponse:
        path = _resolve_input(request.input_name, request.upload_id)
        registry = _registry()
        basis_version = registry.resolved_version("basis", request.basis_version)
        assumption_version = registry.resolved_version(
            "assumption", request.assumption_version)
        try:
            ctr = load_ctr(str(path))
        except Exception as exc:  # noqa: BLE001 - any load failure is a validation result, not a server error
            return ValidateResponse(valid=False, input_name=path.name,
                                    errors=[f"CTR load failed: {exc}"],
                                    basis_version=basis_version,
                                    assumption_version=assumption_version)
        return ValidateResponse(
            valid=True,
            input_name=path.name,
            active_products=list(ctr.active_products),
            warnings=list(getattr(ctr, "warnings", []) or []),
            basis_version=basis_version,
            assumption_version=assumption_version,
        )

    @app.post("/api/v1/jobs", response_model=JobSubmitted, status_code=202)
    def submit_job(request: JobRequest) -> JobSubmitted:
        path = _resolve_input(request.input_name, request.upload_id)
        registry = _registry()
        basis_version = registry.resolved_version("basis", request.basis_version)
        assumption_version = registry.resolved_version(
            "assumption", request.assumption_version)

        def _work(job: Job):
            job.phase = "pricing"
            return run_quote(path,
                             registry.basis_bundle(request.basis_version),
                             registry.assumption_bundle(request.assumption_version),
                             basis_version=basis_version,
                             assumption_version=assumption_version)

        job = _jobs().submit(_work, idempotency_key=request.idempotency_key)
        return JobSubmitted(job_id=job.id, status=job.status)

    @app.get("/api/v1/jobs/{job_id}", response_model=JobStatus)
    def job_status(job_id: str) -> JobStatus:
        job = _jobs().get(job_id)
        error = (JobError(code=job.error_code or "PRICING_FAILED",
                          message=job.error_message or "")
                 if job.status == "failed" else None)
        return JobStatus(id=job.id, status=job.status, phase=job.phase,
                         result_id=job.result_id, error=error)

    @app.get("/api/v1/quotes/{result_id}", response_model=QuoteSummary)
    def quote_summary(result_id: str) -> QuoteSummary:
        result = _jobs().get_result(result_id)
        summary = single_product_summary(result)
        rows = [ProductSummaryRow(**row) for row in summary.to_dicts()]
        return QuoteSummary(
            result_id=result_id,
            scheme_name=result.scheme_name,
            quote_number=result.quote_number,
            calculation_date=result.calculation_date,
            active_products=list(result.active_products),
            aggregates=result.aggregates,
            warnings=result.warnings,
            timings=result.timings,
            basis_version=result.basis_version,
            assumption_version=result.assumption_version,
            products=rows,
        )

    @app.get("/api/v1/quotes/{result_id}/members", response_model=MembersPage)
    def quote_members(result_id: str,
                      product: str = Query(...),
                      offset: int = Query(0, ge=0),
                      limit: int = Query(200, ge=1)) -> MembersPage:
        result = _jobs().get_result(result_id)
        df = result.per_product_results.get(product)
        if df is None:
            raise ApiError("INVALID_INPUT",
                           f"No results for product {product!r}; "
                           f"active products: {sorted(result.per_product_results)}",
                           status=404)
        limit = min(limit, _MAX_MEMBERS_PAGE)
        page = df.slice(offset, limit)
        return MembersPage(
            result_id=result_id, product=product, offset=offset,
            limit=limit, total=df.height, columns=df.columns,
            rows=[{k: _json_safe(v) for k, v in row.items()}
                  for row in page.to_dicts()],
        )

    return app


def _json_safe(value: Any) -> Any:
    if value is None or isinstance(value, (bool, int, str)):
        return value
    if isinstance(value, float):
        return value if math.isfinite(value) else None
    if isinstance(value, Decimal):
        return float(value)
    if isinstance(value, (date, datetime)):
        return value.isoformat()
    return str(value)
