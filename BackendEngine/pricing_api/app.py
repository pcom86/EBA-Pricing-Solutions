from __future__ import annotations

from collections.abc import AsyncIterator
from contextlib import asynccontextmanager
from pathlib import Path
from typing import Any

from fastapi import FastAPI
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import RedirectResponse
from gap_config.settings import Settings

from gap_config import get_settings
from pricing_api.autosaves import AutosaveStore
from pricing_api.errors import ApiError, install_error_handlers
from pricing_api.jobs import JobStore
from pricing_api.routes import api_router
from pricing_api.scheme_reference import SchemeReferenceStore
from pricing_api.snapshots import SnapshotRegistry


def create_app(
    settings: Settings | None = None,
    *,
    autosave_database_path: str | Path | None = None,
    reference_database_path: str | Path | None = None,
) -> FastAPI:
    @asynccontextmanager
    async def lifespan(app: FastAPI) -> AsyncIterator[None]:
        app.state.settings = settings or get_settings()
        app.state.settings.validate_runtime()
        app.state.registry = SnapshotRegistry(app.state.settings)
        app.state.jobs = JobStore(app.state.settings.pricing_workers)
        app.state.autosaves = AutosaveStore(autosave_database_path)
        app.state.scheme_references = SchemeReferenceStore(reference_database_path)
        app.state.uploads = {}
        app.state.upload_dir = Path(app.state.settings.staging_dir) / "uploads"
        app.state.upload_dir.mkdir(parents=True, exist_ok=True)
        yield
        app.state.jobs.shutdown()

    app = FastAPI(title="GAP Pricing API", version="0.1.0", lifespan=lifespan)
    app.add_middleware(
        CORSMiddleware,
        allow_origins=["*"],  # restrict to approved origins before deployment
        allow_methods=["*"],
        allow_headers=["*"],
    )
    install_error_handlers(app)

    @app.get("/", include_in_schema=False)
    def api_root() -> RedirectResponse:
        return RedirectResponse(url="/docs")

    @app.get("/health/live")
    def live() -> dict[str, str]:
        return {"status": "ok"}

    @app.get("/health/ready")
    def ready() -> dict[str, Any]:
        detail: dict[str, Any] = {}
        is_ready = True
        for kind in ("basis", "assumption"):
            try:
                detail[kind] = app.state.registry.resolved_version(kind)
            except ApiError as exc:
                detail[kind] = None
                is_ready = False
                detail[f"{kind}_error"] = exc.message
        return {"ready": is_ready, **detail}

    app.include_router(api_router)
    return app
