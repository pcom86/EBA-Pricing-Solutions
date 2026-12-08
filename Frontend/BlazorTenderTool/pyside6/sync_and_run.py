"""Synchronize the manifest-listed package into the per-user cache and launch it."""
from __future__ import annotations

import hashlib
import json
import os
import re
import shutil
import sys
import subprocess
import tempfile
from datetime import datetime
from pathlib import Path, PurePosixPath
from typing import Dict, List, Optional, Tuple

PYTHON_APP_ROOT = Path(__file__).resolve().parent
REPOSITORY_ROOT = PYTHON_APP_ROOT.parent
if str(PYTHON_APP_ROOT) not in sys.path:
    sys.path.insert(0, str(PYTHON_APP_ROOT))

sys.dont_write_bytecode = True
from ship_rules import MANIFEST_NAME, RETIRED_CACHE_DIRS, is_shipped

SOURCE = REPOSITORY_ROOT
SOURCE_MANIFEST = PYTHON_APP_ROOT / MANIFEST_NAME
LOCAL_HOME = Path(os.environ.get("TENDERTOOL_HOME") or
                  Path(os.environ.get("LOCALAPPDATA") or Path.home()) / "TenderTool")
LOCAL_CACHE = LOCAL_HOME / "cache"
RESCUE_ROOT = LOCAL_HOME / "rescued"
_CHUNK = 1024 * 1024
_SHA256 = re.compile(r"[0-9a-f]{64}\Z")
_LEGACY_CACHE_DIRS = frozenset({
    "benefits", "calculators", "core", "dataio", "products", "rules", "ui",
})
_LEGACY_CACHE_FILES = frozenset({
    "build_bundle.py", "build_category_master.py", "build_manifest.py",
    "build_requirements.py", "category_to_parquet.py", "check_deps.py",
    "cross_field_rules.parquet", "main.py", "master_to_parquet.py",
    "orb_card.py", "orb_details.py", "orb_master_data.py", "orb_to_parquet.py",
    "requirements.txt", "run.bat", "ship_rules.py", "sync_and_run.py",
})


def _say(text: str) -> None:
    print(text, flush=True)


def _relative_parts(value: object) -> Optional[Tuple[str, ...]]:
    if not isinstance(value, str) or not value or "\\" in value:
        return None
    relative = PurePosixPath(value)
    if relative.is_absolute() or value != relative.as_posix():
        return None
    parts = relative.parts
    if not parts or any(part in {"", ".", ".."} for part in parts):
        return None
    return parts


def read_manifest(path: Path) -> Optional[Tuple[dict, bytes]]:
    """Return a validated manifest and its raw bytes, or None if it is unusable."""
    try:
        raw = path.read_bytes()
        data = json.loads(raw.decode("utf-8"))
    except (OSError, ValueError, UnicodeError):
        return None
    files = data.get("files") if isinstance(data, dict) else None
    if not isinstance(files, dict):
        return None
    for relative, digest in files.items():
        if _relative_parts(relative) is None or not isinstance(digest, str) \
                or not _SHA256.fullmatch(digest):
            return None
    if "file_count" in data and data["file_count"] != len(files):
        return None
    return data, raw


def _cache_path(root: Path, relative: str) -> Path:
    parts = _relative_parts(relative)
    if parts is None:
        raise ValueError(f"Invalid package-relative path: {relative!r}")
    return root.joinpath(*parts)


def _sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with open(path, "rb") as stream:
        for chunk in iter(lambda: stream.read(_CHUNK), b""):
            digest.update(chunk)
    return digest.hexdigest()


def rescue_files(cache: Path, rels: List[Path], dest_root: Path) -> List[Path]:
    """Copy cache files to a per-user rescue folder before a package path is overwritten."""
    rescued = []
    for relative in rels:
        target = dest_root / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(cache / relative, target)
        rescued.append(target)
    return rescued


def remove_retired_dirs(cache: Path, rescue_dest: Path) -> List[str]:
    """Remove obsolete test folders, rescuing non-application files first."""
    removed = []
    for name in RETIRED_CACHE_DIRS:
        folder = cache / name
        if not folder.is_dir():
            continue
        for path in folder.rglob("*"):
            if path.is_file() and path.suffix.lower() not in {".py", ".pyc", ".json", ".ttgolden"}:
                target = rescue_dest / path.relative_to(cache)
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(path, target)
        shutil.rmtree(folder)
        removed.append(name)
    return removed


def verify_cache(cache: Path, manifest: dict) -> List[str]:
    """Compare every staged package file with its manifest digest."""
    problems = []
    for relative, expected in manifest["files"].items():
        path = _cache_path(cache, relative)
        try:
            actual = _sha256(path)
        except FileNotFoundError:
            problems.append(f"missing  {relative}")
            continue
        except OSError as exc:
            problems.append(f"unreadable {relative}: {exc}")
            continue
        if actual != expected:
            problems.append(f"differs  {relative}")
    return problems


def _write_atomic(path: Path, data: bytes) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    fd, temporary = tempfile.mkstemp(dir=str(path.parent), prefix=".manifest_tmp_")
    try:
        with os.fdopen(fd, "wb") as stream:
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(temporary, path)
    except BaseException:
        if os.path.exists(temporary):
            os.remove(temporary)
        raise


def _managed_cache_path(relative: str) -> bool:
    parts = _relative_parts(relative)
    if parts is None:
        return False
    path = PurePosixPath(relative)
    if is_shipped(path):
        return True
    return (len(parts) == 1 and parts[0].lower() in _LEGACY_CACHE_FILES) \
        or parts[0].lower() in _LEGACY_CACHE_DIRS


def _previous_package_paths() -> set[str]:
    paths: set[str] = set()
    for stamp in (LOCAL_CACHE / MANIFEST_NAME, LOCAL_CACHE / "pyside6" / MANIFEST_NAME):
        previous = read_manifest(stamp)
        if previous is not None:
            paths.update(
                relative for relative in previous[0]["files"]
                if _managed_cache_path(relative)
            )
    return paths


def _stage_package(stage: Path, manifest: dict) -> None:
    for relative, expected in manifest["files"].items():
        if not is_shipped(PurePosixPath(relative)):
            raise ValueError(f"Manifest includes a non-package path: {relative}")
        source = _cache_path(SOURCE, relative)
        if not source.is_file():
            raise FileNotFoundError(f"Manifest source file is missing: {source}")
        if _sha256(source) != expected:
            raise ValueError(f"Source changed after manifest generation: {relative}")
        target = _cache_path(stage, relative)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, target)


def _remove_stale_package_files(cache: Path, previous: set[str], current: set[str]) -> None:
    for relative in sorted(previous - current):
        target = _cache_path(cache, relative)
        if target.is_file():
            target.unlink()
    for relative in sorted(previous - current, key=lambda value: value.count("/"), reverse=True):
        parent = _cache_path(cache, relative).parent
        while parent != cache:
            try:
                parent.rmdir()
            except OSError:
                break
            parent = parent.parent


def sync(manifest: dict, manifest_bytes: bytes) -> int:
    """Copy only manifest-listed files and verify them before stamping the cache."""
    _say("Local cache is stale or missing - syncing the approved package...")
    LOCAL_CACHE.mkdir(parents=True, exist_ok=True)
    previous = _previous_package_paths()
    current = set(manifest["files"])
    stamp = datetime.now().strftime("%Y%m%d_%H%M%S")
    rescue_dest = RESCUE_ROOT / stamp

    with tempfile.TemporaryDirectory(prefix="TenderTool-package-") as directory:
        stage = Path(directory)
        try:
            _stage_package(stage, manifest)
            conflicts = []
            for relative, expected in manifest["files"].items():
                target = _cache_path(LOCAL_CACHE, relative)
                if target.is_file() and relative not in previous and _sha256(target) != expected:
                    conflicts.append(Path(*_relative_parts(relative)))
            if conflicts:
                rescued = rescue_files(LOCAL_CACHE, conflicts, rescue_dest)
                _say(f"  Rescued {len(rescued)} user file(s) that occupied package paths to:\n    {rescue_dest}")

            for relative in manifest["files"]:
                source = _cache_path(stage, relative)
                target = _cache_path(LOCAL_CACHE, relative)
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(source, target)
        except (OSError, ValueError) as exc:
            _say(f"[FATAL] package staging or cache copy failed: {exc}")
            return 1

    problems = verify_cache(LOCAL_CACHE, manifest)
    if problems:
        _say(f"[FATAL] {len(problems)} cached package file(s) failed manifest verification:")
        for line in problems[:10]:
            _say(f"      {line}")
        return 1

    try:
        _remove_stale_package_files(LOCAL_CACHE, previous, current)
        retired = remove_retired_dirs(LOCAL_CACHE, rescue_dest)
        if retired:
            _say(f"  Removed retired cache folder(s): {', '.join(retired)}")
    except OSError as exc:
        _say(f"[FATAL] cache cleanup failed: {exc}")
        return 1

    legacy_stamp = LOCAL_CACHE / MANIFEST_NAME
    if legacy_stamp.exists() and read_manifest(legacy_stamp) is not None:
        legacy_stamp.unlink()
    _write_atomic(LOCAL_CACHE / "pyside6" / MANIFEST_NAME, manifest_bytes)
    _say("Sync complete.")
    return 0


def launch() -> int:
    local_main = LOCAL_CACHE / "pyside6" / "main.py"
    if not local_main.is_file():
        _say(f"[FATAL] {local_main} not found after sync")
        return 1
    env = os.environ.copy()
    env["TENDERTOOL_SOURCE_ROOT"] = str(SOURCE)
    _say("Starting the Tender Tool...")
    return subprocess.run(
        [sys.executable, str(local_main)], cwd=str(LOCAL_CACHE), env=env
    ).returncode


def main(argv: Optional[List[str]] = None) -> int:
    args = sys.argv[1:] if argv is None else argv
    source = read_manifest(SOURCE_MANIFEST)
    if source is None:
        _say(f"[FATAL] {SOURCE_MANIFEST} missing or invalid; run pyside6/tools/build_manifest.py.")
        return 1
    manifest, manifest_bytes = source

    local = read_manifest(LOCAL_CACHE / "pyside6" / MANIFEST_NAME)
    if local is None or local[0].get("combined_hash") != manifest.get("combined_hash"):
        rc = sync(manifest, manifest_bytes)
        if rc:
            return rc
    else:
        _say("Local cache is up to date - skipping sync.")
    if "--sync-only" in args:
        return 0
    return launch()


if __name__ == "__main__":
    sys.exit(main())
