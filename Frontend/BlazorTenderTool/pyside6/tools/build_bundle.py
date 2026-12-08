"""
Bundle all tender_tool .py source into a single zipimport-able archive.
Run this (via the notebook cell below) any time source changes, as part
of the normal promote step - NOT run by end users.
"""
import zipfile, hashlib, json, time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BUNDLE = ROOT / "app_bundle.pyz"
MANIFEST = ROOT / "app_bundle_manifest.json"

EXCLUDE_DIRS = {"Archive", "dev", "__pycache__", ".ipynb_checkpoints", "tests", "tools", "scripts"}
EXCLUDE_NAMES = {"main.py", "build_bundle.py", "build_requirements.py", "check_deps.py"}

def should_include(p: Path) -> bool:
    rel = p.relative_to(ROOT)
    if any(part in EXCLUDE_DIRS for part in rel.parts[:-1]):
        return False
    if rel.name in EXCLUDE_NAMES or rel.stem.endswith("_dev"):
        return False
    return p.suffix == ".py"

files = sorted(p for p in ROOT.rglob("*.py") if should_include(p))
if not files:
    raise SystemExit("No files matched - check EXCLUDE_DIRS/EXCLUDE_NAMES")

with zipfile.ZipFile(BUNDLE, "w", zipfile.ZIP_DEFLATED) as zf:
    for f in files:
        zf.write(f, arcname=str(f.relative_to(ROOT)))

entries = {}
for f in files:
    data = f.read_bytes()
    entries[str(f.relative_to(ROOT))] = {
        "sha256": hashlib.sha256(data).hexdigest(),
        "mtime": f.stat().st_mtime,
    }
combined = hashlib.sha256("".join(sorted(e["sha256"] for e in entries.values())).encode()).hexdigest()
MANIFEST.write_text(json.dumps({
    "built_at": time.time(),
    "file_count": len(files),
    "combined_hash": combined,
    "files": entries,
}, indent=2), encoding="utf-8")

print(f"Bundled {len(files)} files -> {BUNDLE}")
print(f"combined_hash: {combined}")