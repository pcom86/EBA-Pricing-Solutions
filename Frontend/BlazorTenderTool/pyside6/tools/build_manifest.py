"""Hash the explicit cache package and write its manifest under pyside6/."""
from __future__ import annotations

import hashlib
import json
import os
import sys
import tempfile
import time
from pathlib import Path
from typing import Dict, List

PYTHON_APP_ROOT = Path(__file__).resolve().parents[1]
REPOSITORY_ROOT = PYTHON_APP_ROOT.parent
if str(PYTHON_APP_ROOT) not in sys.path:
    sys.path.insert(0, str(PYTHON_APP_ROOT))

sys.dont_write_bytecode = True   # run.bat uses -I, which ignores PYTHONDONTWRITEBYTECODE: never write .pyc onto J:
from ship_rules import MANIFEST_NAME, is_excluded_dir, is_shipped

MANIFEST = PYTHON_APP_ROOT / MANIFEST_NAME
_CHUNK = 1024 * 1024


def sha256_file(path: Path) -> str:
    """Streaming SHA-256 of a file (large data files are never read into memory at once)."""
    digest = hashlib.sha256()
    with open(path, "rb") as fh:
        for chunk in iter(lambda: fh.read(_CHUNK), b""):
            digest.update(chunk)
    return digest.hexdigest()


def shipped_files(root: Path) -> List[Path]:
    """Every shipped file under `root`, as sorted POSIX-style relative paths."""
    out: List[Path] = []
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = sorted(d for d in dirnames if not is_excluded_dir(d))
        for name in filenames:
            rel = (Path(dirpath) / name).relative_to(root)
            if is_shipped(rel):
                out.append(rel)
    return sorted(out, key=lambda p: p.as_posix().lower())


def combined_hash(entries: Dict[str, str]) -> str:
    """Hash over (path, content-hash) pairs, so renames and moves also change the result."""
    digest = hashlib.sha256()
    for rel in sorted(entries):
        digest.update(f"{rel}\0{entries[rel]}\n".encode("utf-8"))
    return digest.hexdigest()


def build_manifest(root: Path) -> dict:
    entries = {rel.as_posix(): sha256_file(root / rel) for rel in shipped_files(root)}
    return {
        "manifest_format": 2,
        "built_at": time.time(),
        "file_count": len(entries),
        "combined_hash": combined_hash(entries),
        "files": entries,
    }


def write_atomic(path: Path, text: str) -> None:
    fd, tmp = tempfile.mkstemp(dir=str(path.parent), prefix=".manifest_tmp_")
    try:
        with os.fdopen(fd, "w", encoding="utf-8", newline="\n") as fh:
            fh.write(text)
            fh.flush()
            os.fsync(fh.fileno())
        os.replace(tmp, path)
    except BaseException:
        if os.path.exists(tmp):
            os.remove(tmp)
        raise


def main() -> int:
    try:
        manifest = build_manifest(REPOSITORY_ROOT)
        write_atomic(MANIFEST, json.dumps(manifest, indent=2))
    except OSError as exc:
        print(f"[FATAL] could not build {MANIFEST}: {exc}", file=sys.stderr)
        return 1
    print(f"Hashed {manifest['file_count']} files -> {MANIFEST}")
    print(f"combined_hash: {manifest['combined_hash']}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
