from __future__ import annotations

import base64
import binascii
import ipaddress
import math
import re
import uuid
from collections.abc import Callable
from datetime import date, datetime
from decimal import Decimal
from pathlib import Path
from typing import Any
from urllib.parse import urlsplit

from ctr_loader.ctr_loader_v2 import load_ctr
from ctr_loader.products_registry import PRODUCT_REGISTRY
from fastapi import APIRouter, Depends, Query, Request, Response, UploadFile
from fastapi.responses import FileResponse
from pricing_engine.pricing_service import run_quote
from pricing_engine.result_summary import single_product_summary

from pricing_api.autosaves import (
    AutosaveConflict,
    AutosaveMetadata,
    AutosaveNotFound,
    AutosavePayloadTooLarge,
    AutosaveSnapshot,
    InvalidAutosavePayload,
    ticks_to_datetime,
)
from pricing_api.errors import ApiError, not_found
from pricing_api.jobs import Job
from pricing_api.models import (
    AutosaveListResponse,
    AutosaveMetadataResponse,
    AutosaveMigrationResponse,
    AutosaveReleaseRequest,
    AutosaveSaveRequest,
    AutosaveSnapshotResponse,
    JobError,
    JobRequest,
    JobStatus,
    JobSubmitted,
    LegacyAutosaveImportRequest,
    LegacyAutosaveImportResponse,
    MembersPage,
    ProductInfo,
    ProductsResponse,
    ProductSummaryRow,
    QuoteSummary,
    SchemeCommissionBand,
    SchemeReferenceImportRequest,
    SchemeReferenceImportResponse,
    SchemeReferenceOptionsResponse,
    SnapshotInfo,
    SnapshotsResponse,
    UploadResponse,
    ValidateRequest,
    ValidateResponse,
)
from pricing_api.scheme_reference import (
    SchemeReferenceImportRejected,
    SchemeReferenceUnavailable,
)
from pricing_api.snapshots import SnapshotRegistry


def _require_loopback(request: Request) -> None:
    client = request.client
    try:
        is_loopback = client is not None and ipaddress.ip_address(client.host).is_loopback
    except ValueError:
        is_loopback = False
    if not is_loopback:
        raise ApiError(
            "LOCAL_ONLY",
            "Local-only API endpoints are available only to local clients",
            status=403,
        )


def _require_local_reference_access(request: Request) -> None:
    _require_loopback(request)
    origin = request.headers.get("origin")
    if not origin:
        return
    try:
        parsed = urlsplit(origin)
        host = parsed.hostname
        is_local_origin = (
            parsed.scheme in {"http", "https"}
            and host is not None
            and (
                host.lower() == "localhost"
                or ipaddress.ip_address(host).is_loopback
            )
        )
    except ValueError:
        is_local_origin = False
    if not is_local_origin:
        raise ApiError(
            "LOCAL_ONLY",
            "Scheme reference endpoints are available only to local clients",
            status=403,
        )


def _scheme_references(request: Request) -> Any:
    return request.app.state.scheme_references


def _scheme_reference_error(operation: Callable[[], Any]) -> Any:
    try:
        return operation()
    except SchemeReferenceUnavailable as exc:
        raise ApiError(
            "REFERENCE_DATA_UNAVAILABLE",
            str(exc),
            status=503,
        ) from exc


api_router = APIRouter()

_SAFE_NAME = re.compile(r"^[A-Za-z0-9][A-Za-z0-9 ._()\-]*$")
_MAX_UPLOAD_BYTES = 100 * 1024 * 1024
_MAX_MEMBERS_PAGE = 1000
_REFERENCE_GROUPS = frozenset({"category", "orb", "scheme"})
_FINGERPRINT = re.compile(r"^[0-9a-f]{64}$")


@api_router.get(
    "/api/v1/scheme-reference/options",
    response_model=SchemeReferenceOptionsResponse,
)
def scheme_reference_options(
    request: Request,
    _: None = Depends(_require_local_reference_access),
) -> SchemeReferenceOptionsResponse:
    result = _scheme_reference_error(
        lambda: _scheme_references(request).get_options()
    )
    return SchemeReferenceOptionsResponse.model_validate(result)


@api_router.get("/api/v1/scheme-reference/assignments", response_model=list[str])
def scheme_reference_assignments(
    request: Request,
    role: str = Query(min_length=1, max_length=20, pattern="^(DOER|CHECKER)$"),
    quote_type: str = Query(min_length=1, max_length=100),
    _: None = Depends(_require_local_reference_access),
) -> list[str]:
    return _scheme_reference_error(
        lambda: _scheme_references(request).get_assignments(role, quote_type)
    )


@api_router.get(
    "/api/v1/scheme-reference/secondary-industries",
    response_model=list[str],
)
def scheme_reference_secondary_industries(
    request: Request,
    primary_industry: str = Query(max_length=250),
    _: None = Depends(_require_local_reference_access),
) -> list[str]:
    return _scheme_reference_error(
        lambda: _scheme_references(request).get_secondary_industries(
            primary_industry
        )
    )


@api_router.get(
    "/api/v1/scheme-reference/commission-bands",
    response_model=list[SchemeCommissionBand],
)
def scheme_reference_commission_bands(
    request: Request,
    commission_scale: str = Query(min_length=1, max_length=100),
    intermediary: str = Query(min_length=1, max_length=100),
    _: None = Depends(_require_local_reference_access),
) -> list[SchemeCommissionBand]:
    rows = _scheme_reference_error(
        lambda: _scheme_references(request).get_commission_bands(
            commission_scale, intermediary
        )
    )
    return [SchemeCommissionBand.model_validate(row) for row in rows]


@api_router.post(
    "/api/v1/scheme-reference/import",
    response_model=SchemeReferenceImportResponse,
)
def import_scheme_reference_snapshot(
    payload: SchemeReferenceImportRequest,
    request: Request,
    _: None = Depends(_require_local_reference_access),
) -> SchemeReferenceImportResponse:
    try:
        result = _scheme_references(request).import_snapshot(payload)
    except SchemeReferenceUnavailable as exc:
        raise ApiError(
            "REFERENCE_DATA_UNAVAILABLE",
            str(exc),
            status=503,
        ) from exc
    except SchemeReferenceImportRejected as exc:
        raise ApiError(
            "REFERENCE_IMPORT_REJECTED",
            str(exc),
            status=409,
        ) from exc
    return SchemeReferenceImportResponse.model_validate(result)


def _safe_filename(name: str) -> str:
    candidate = Path(name).name
    if not candidate or not _SAFE_NAME.match(candidate) or ".." in candidate:
        raise ApiError("INVALID_INPUT", "Invalid file name")
    return candidate


def _registry(request: Request) -> SnapshotRegistry:
    return request.app.state.registry  # type: ignore[no-any-return]


def _resolve_input(
    request: Request,
    input_name: str | None,
    upload_id: str | None,
) -> Path:
    if bool(input_name) == bool(upload_id):
        raise ApiError(
            "INVALID_INPUT",
            "Exactly one of input_name or upload_id is required",
        )
    if upload_id:
        path = request.app.state.uploads.get(upload_id)
        if path is None:
            raise not_found(f"No upload with id {upload_id}")
        return path
    assert input_name is not None
    name = _safe_filename(input_name)
    path = Path(request.app.state.settings.input_dir) / name
    if not path.is_file():
        raise ApiError("INVALID_INPUT", f"Input not found: {name}", status=404)
    return path


@api_router.get("/api/v1/snapshots", response_model=SnapshotsResponse)
def snapshots(request: Request) -> SnapshotsResponse:
    registry = _registry(request)
    return SnapshotsResponse(
        basis=SnapshotInfo(
            versions=registry.versions("basis"),
            default=registry.configured_default("basis"),
        ),
        assumptions=SnapshotInfo(
            versions=registry.versions("assumption"),
            default=registry.configured_default("assumption"),
        ),
    )


@api_router.get("/api/v1/reference/datasets")
def reference_datasets(request: Request) -> dict[str, list[str]]:
    root = Path(request.app.state.settings.master_data_root)
    return {
        group: sorted(path.name for path in (root / group).glob("*.parquet"))
        if (root / group).is_dir()
        else []
        for group in sorted(_REFERENCE_GROUPS)
    }


@api_router.get("/api/v1/reference/{group}/{name}")
def reference_file(request: Request, group: str, name: str) -> FileResponse:
    if group not in _REFERENCE_GROUPS:
        raise ApiError("INVALID_INPUT", f"Unknown reference group {group!r}", status=404)
    safe = _safe_filename(name)
    if not safe.endswith(".parquet"):
        raise ApiError("INVALID_INPUT", "Reference datasets are parquet files")
    path = Path(request.app.state.settings.master_data_root) / group / safe
    if not path.is_file():
        raise not_found(f"No reference dataset {group}/{safe}")
    return FileResponse(
        path,
        media_type="application/octet-stream",
        filename=safe,
    )


@api_router.get("/api/v1/products", response_model=ProductsResponse)
def products() -> ProductsResponse:
    return ProductsResponse(
        products=[
            ProductInfo(
                key=spec.key,
                display_name=spec.display_name,
                rating_type=spec.rating_type,
                member_source=spec.member_source,
                cover_column=spec.cover_column,
            )
            for spec in PRODUCT_REGISTRY.values()
        ]
    )


@api_router.post("/api/v1/uploads", response_model=UploadResponse, status_code=201)
async def upload(request: Request, file: UploadFile) -> UploadResponse:
    name = _safe_filename(file.filename or "upload.ctr")
    upload_id = uuid.uuid4().hex
    target = request.app.state.upload_dir / f"{upload_id}_{name}"
    size = 0
    with target.open("wb") as out:
        while chunk := await file.read(1 << 20):
            size += len(chunk)
            if size > _MAX_UPLOAD_BYTES:
                target.unlink(missing_ok=True)
                raise ApiError("INVALID_INPUT", "Upload exceeds size limit", status=413)
            out.write(chunk)
    request.app.state.uploads[upload_id] = target
    return UploadResponse(upload_id=upload_id, input_name=name, size_bytes=size)


@api_router.post("/api/v1/quotes/validate", response_model=ValidateResponse)
def validate(request: Request, body: ValidateRequest) -> ValidateResponse:
    path = _resolve_input(request, body.input_name, body.upload_id)
    registry = _registry(request)
    basis_version = registry.resolved_version("basis", body.basis_version)
    assumption_version = registry.resolved_version("assumption", body.assumption_version)
    try:
        ctr = load_ctr(str(path))
    except Exception as exc:  # noqa: BLE001 - load failures are validation results
        return ValidateResponse(
            valid=False,
            input_name=path.name,
            errors=[f"CTR load failed: {exc}"],
            basis_version=basis_version,
            assumption_version=assumption_version,
        )
    return ValidateResponse(
        valid=True,
        input_name=path.name,
        active_products=list(ctr.active_products),
        warnings=list(getattr(ctr, "warnings", []) or []),
        basis_version=basis_version,
        assumption_version=assumption_version,
    )


@api_router.post("/api/v1/jobs", response_model=JobSubmitted, status_code=202)
def submit_job(request: Request, body: JobRequest) -> JobSubmitted:
    path = _resolve_input(request, body.input_name, body.upload_id)
    registry = _registry(request)
    basis_version = registry.resolved_version("basis", body.basis_version)
    assumption_version = registry.resolved_version("assumption", body.assumption_version)

    def work(job: Job) -> Any:
        job.phase = "pricing"
        return run_quote(
            path,
            registry.basis_bundle(body.basis_version),
            registry.assumption_bundle(body.assumption_version),
            basis_version=basis_version,
            assumption_version=assumption_version,
        )

    job = request.app.state.jobs.submit(work, idempotency_key=body.idempotency_key)
    return JobSubmitted(job_id=job.id, status=job.status)


@api_router.get("/api/v1/jobs/{job_id}", response_model=JobStatus)
def job_status(request: Request, job_id: str) -> JobStatus:
    job = request.app.state.jobs.get(job_id)
    error = (
        JobError(
            code=job.error_code or "PRICING_FAILED",
            message=job.error_message or "",
        )
        if job.status == "failed"
        else None
    )
    return JobStatus(
        id=job.id,
        status=job.status,
        phase=job.phase,
        result_id=job.result_id,
        error=error,
    )


@api_router.get("/api/v1/quotes/{result_id}", response_model=QuoteSummary)
def quote_summary(request: Request, result_id: str) -> QuoteSummary:
    result = request.app.state.jobs.get_result(result_id)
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


@api_router.get("/api/v1/quotes/{result_id}/members", response_model=MembersPage)
def quote_members(
    request: Request,
    result_id: str,
    product: str = Query(...),
    offset: int = Query(0, ge=0),
    limit: int = Query(200, ge=1),
) -> MembersPage:
    result = request.app.state.jobs.get_result(result_id)
    frame = result.per_product_results.get(product)
    if frame is None:
        raise ApiError(
            "INVALID_INPUT",
            f"No results for product {product!r}; "
            f"active products: {sorted(result.per_product_results)}",
            status=404,
        )
    limit = min(limit, _MAX_MEMBERS_PAGE)
    page = frame.slice(offset, limit)
    return MembersPage(
        result_id=result_id,
        product=product,
        offset=offset,
        limit=limit,
        total=frame.height,
        columns=frame.columns,
        rows=[{key: _json_safe(value) for key, value in row.items()} for row in page.to_dicts()],
    )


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


autosave_router = APIRouter(
    prefix="/api/v1/autosaves",
    dependencies=[Depends(_require_loopback)],
)


def _decode_snapshot(request: Request, value: str) -> bytes:
    maximum = request.app.state.autosaves.maximum_snapshot_bytes
    maximum_encoded = ((maximum + 2) // 3) * 4
    if len(value) > maximum_encoded:
        raise ApiError("INVALID_INPUT", "Autosave snapshot exceeds the size limit", status=413)
    try:
        snapshot = base64.b64decode(value, validate=True)
    except (binascii.Error, ValueError) as exc:
        raise ApiError("INVALID_INPUT", "Autosave snapshot is not valid base64") from exc
    if not snapshot:
        raise ApiError("INVALID_INPUT", "Autosave snapshot is empty")
    if len(snapshot) > maximum:
        raise ApiError("INVALID_INPUT", "Autosave snapshot exceeds the size limit", status=413)
    return snapshot


def _metadata_response(metadata: AutosaveMetadata) -> AutosaveMetadataResponse:
    return AutosaveMetadataResponse(
        workspace_id=metadata.workspace_id,
        version=metadata.version,
        saved_at=ticks_to_datetime(metadata.saved_at_ticks),
    )


def _snapshot_response(snapshot: AutosaveSnapshot) -> AutosaveSnapshotResponse:
    return AutosaveSnapshotResponse(
        workspace_id=snapshot.workspace_id,
        version=snapshot.version,
        saved_at=ticks_to_datetime(snapshot.saved_at_ticks),
        snapshot_base64=base64.b64encode(snapshot.snapshot).decode("ascii"),
    )


@autosave_router.post("", response_model=AutosaveMetadataResponse)
def save_autosave(request: Request, body: AutosaveSaveRequest) -> AutosaveMetadataResponse:
    snapshot = _decode_snapshot(request, body.snapshot_base64)
    try:
        metadata = request.app.state.autosaves.save(
            body.workspace_id,
            body.expected_version,
            snapshot,
        )
    except AutosaveConflict as exc:
        raise ApiError("AUTOSAVE_CONFLICT", str(exc), status=409) from exc
    except InvalidAutosavePayload as exc:
        raise ApiError("INVALID_INPUT", str(exc)) from exc
    except AutosavePayloadTooLarge as exc:
        raise ApiError("INVALID_INPUT", str(exc), status=413) from exc
    return _metadata_response(metadata)


@autosave_router.get("/recoverable", response_model=AutosaveListResponse)
def list_recoverable_autosaves(request: Request) -> AutosaveListResponse:
    entries = request.app.state.autosaves.list_recoverable()
    return AutosaveListResponse(
        autosaves=[_metadata_response(entry) for entry in entries]
    )


@autosave_router.get("/{workspace_id}", response_model=AutosaveSnapshotResponse)
def get_recoverable_autosave(
    request: Request,
    workspace_id: uuid.UUID,
    version: int = Query(..., ge=1),
) -> AutosaveSnapshotResponse:
    try:
        snapshot = request.app.state.autosaves.get_recoverable(workspace_id, version)
    except AutosaveNotFound as exc:
        raise not_found(str(exc)) from exc
    return _snapshot_response(snapshot)


@autosave_router.delete("/{workspace_id}", status_code=204)
def clear_recoverable_autosave(
    request: Request,
    workspace_id: uuid.UUID,
    version: int = Query(..., ge=1),
) -> Response:
    try:
        request.app.state.autosaves.clear_recoverable(workspace_id, version)
    except AutosaveNotFound as exc:
        raise not_found(str(exc)) from exc
    return Response(status_code=204)


@autosave_router.post("/{workspace_id}/release", status_code=204)
def release_autosave(
    request: Request,
    workspace_id: uuid.UUID,
    body: AutosaveReleaseRequest,
) -> Response:
    try:
        request.app.state.autosaves.release(workspace_id, body.version)
    except AutosaveConflict as exc:
        raise ApiError("AUTOSAVE_CONFLICT", str(exc), status=409) from exc
    return Response(status_code=204)


@autosave_router.post("/legacy/import", response_model=LegacyAutosaveImportResponse)
def import_legacy_autosave(
    request: Request,
    body: LegacyAutosaveImportRequest,
) -> LegacyAutosaveImportResponse:
    snapshot = _decode_snapshot(request, body.snapshot_base64)
    try:
        imported = request.app.state.autosaves.import_legacy(
            body.workspace_id,
            body.version,
            body.saved_at_ticks,
            body.lease_until_ticks,
            snapshot,
        )
    except AutosaveConflict as exc:
        raise ApiError("AUTOSAVE_CONFLICT", str(exc), status=409) from exc
    except InvalidAutosavePayload as exc:
        raise ApiError("INVALID_INPUT", str(exc)) from exc
    except AutosavePayloadTooLarge as exc:
        raise ApiError("INVALID_INPUT", str(exc), status=413) from exc
    return LegacyAutosaveImportResponse(imported=imported)


@autosave_router.get(
    "/legacy-migrations/{source_fingerprint}",
    response_model=AutosaveMigrationResponse,
)
def legacy_migration_status(
    request: Request,
    source_fingerprint: str,
) -> AutosaveMigrationResponse:
    if not _FINGERPRINT.fullmatch(source_fingerprint):
        raise ApiError("INVALID_INPUT", "Invalid migration fingerprint")
    return AutosaveMigrationResponse(
        completed=request.app.state.autosaves.migration_completed(source_fingerprint)
    )


@autosave_router.post("/legacy-migrations/{source_fingerprint}/complete", status_code=204)
def complete_legacy_migration(request: Request, source_fingerprint: str) -> Response:
    if not _FINGERPRINT.fullmatch(source_fingerprint):
        raise ApiError("INVALID_INPUT", "Invalid migration fingerprint")
    request.app.state.autosaves.complete_migration(source_fingerprint)
    return Response(status_code=204)


api_router.include_router(autosave_router)
