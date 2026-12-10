from __future__ import annotations

import threading
from pathlib import Path, PurePosixPath
from typing import Any

from ctr_loader.assumption_loader import get_assumptions
from ctr_loader.basis_loader import get_basis
from ctr_loader.engine_paths import snapshot_dir
from gap_config.settings import Settings
from gap_config.storage import Storage, is_s3

from pricing_api.errors import ApiError


class SnapshotRegistry:
    """Versioned snapshot provider.

    Directories are resolved per version; bundles are loaded lazily and cached
    (the loaders already memoize by folder, the cache here just avoids
    re-resolving). Snapshot objects must be treated as immutable.
    """

    def __init__(self, settings: Settings) -> None:
        self._settings = settings
        self._lock = threading.Lock()
        self._dirs: dict[tuple[str, str | None], Path] = {}
        self._bundles: dict[tuple[str, str], Any] = {}

    def _root_and_default(self, kind: str) -> tuple[str, str | None]:
        if kind == "basis":
            return self._settings.basis_root, self._settings.basis_snapshot
        if kind == "assumption":
            return self._settings.assumption_root, self._settings.assumption_snapshot
        raise ApiError("INVALID_INPUT", f"Unknown snapshot kind: {kind}")

    def versions(self, kind: str) -> list[str]:
        root, _ = self._root_and_default(kind)
        if is_s3(root):
            store = Storage(root)
            versions = {
                PurePosixPath(obj["Key"]).parts[0]
                for obj in store.objects()
                if len(PurePosixPath(obj["Key"]).parts) == 2
                and obj["Key"].endswith(".parquet")
            }
            return sorted(versions)
        base = Path(root)
        if not base.is_dir():
            return []
        return sorted(p.name for p in base.iterdir()
                      if p.is_dir() and any(p.glob("*.parquet")))

    def configured_default(self, kind: str) -> str | None:
        return self._root_and_default(kind)[1]

    def resolve(self, kind: str, name: str | None = None) -> Path:
        key = (kind, name)
        with self._lock:
            cached = self._dirs.get(key)
        if cached is not None:
            return cached
        try:
            folder = snapshot_dir(kind, name)
        except (FileNotFoundError, ValueError) as exc:
            raise ApiError("SNAPSHOT_NOT_FOUND", str(exc), status=404) from exc
        with self._lock:
            self._dirs[key] = folder
        return folder

    def resolved_version(self, kind: str, name: str | None = None) -> str:
        return self.resolve(kind, name).name

    def basis_bundle(self, version: str | None = None):
        return self._bundle("basis", version)

    def assumption_bundle(self, version: str | None = None):
        return self._bundle("assumption", version)

    def _bundle(self, kind: str, version: str | None):
        folder = self.resolve(kind, version)
        key = (kind, str(folder))
        with self._lock:
            cached = self._bundles.get(key)
        if cached is not None:
            return cached
        loader = get_basis if kind == "basis" else get_assumptions
        bundle = loader(str(folder))
        with self._lock:
            self._bundles[key] = bundle
        return bundle
