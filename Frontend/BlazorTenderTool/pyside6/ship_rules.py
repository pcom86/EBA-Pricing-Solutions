"""Explicit allowlist for the PySide6 cache package."""
from __future__ import annotations

import fnmatch
from pathlib import PurePath
from typing import Tuple

MANIFEST_NAME = "manifest.json"

PYTHON_RUNTIME_DIRS: Tuple[str, ...] = (
    "benefits",
    "calculators",
    "core",
    "dataio",
    "products",
    "rules",
    "ui",
)
PYTHON_RUNTIME_FILES: Tuple[str, ...] = (
    "main.py",
    "orb_card.py",
    "orb_details.py",
    "orb_master_data.py",
)
SHARED_RUNTIME_FILES: Tuple[str, ...] = (
    "shared/master-data/category/category_cross_field_rules.parquet",
    "shared/master-data/category/category_detail_fields.parquet",
    "shared/master-data/category/category_dropdowns.parquet",
    "shared/master-data/category/category_fields.parquet",
    "shared/master-data/category/category_keyed_caps.parquet",
    "shared/master-data/category/field_defaults.parquet",
    "shared/master-data/orb/orb_master_data.parquet",
    "shared/master-data/scheme/doer_checker.parquet",
    "shared/master-data/scheme/industry_map.parquet",
    "shared/master-data/scheme/master_validation_list.parquet",
)

REPOSITORY_METADATA_DIRS: Tuple[str, ...] = (".git", ".github", ".migration")
DEVELOPMENT_OUTPUT_DIRS: Tuple[str, ...] = (
    ".vscode", ".idea", ".vs", ".pytest_cache", ".mypy_cache", ".ruff_cache",
    "bin", "obj", "TestResults",
)
EXCLUDE_DIRS: Tuple[str, ...] = (
    "Archive", "Autosave Audit", "__pycache__", "backup", "dev", "docs",
    "dotnet", "scripts", "test-fixtures", "tests", "tools",
) + REPOSITORY_METADATA_DIRS + DEVELOPMENT_OUTPUT_DIRS
RETIRED_CACHE_DIRS: Tuple[str, ...] = ("tests",)

EXCLUDE_FILE_PATTERNS: Tuple[str, ...] = (
    "*.bak_*", "*.ctr", "*.ipynb", "*.log", "*.md", "*.retired_*", "*.ttsave",
    "*.xlsx", "*_BACKUP_*", "*_dev.*", "*_dev?.*", "*_dev??.*", "*_dev_*",
)
EXCLUDE_NAMES: Tuple[str, ...] = (
    MANIFEST_NAME, "app_bundle.pyz", "app_bundle_manifest.json", "build_bundle.py",
    "build_category_master.py", "build_manifest.py", "build_requirements.py",
    "category_to_parquet.py", "check_deps.py", "cross_field_rules.parquet",
    "export_scheme_reference_data.py", "last_error.log", "Launch Tender Tool.bat",
    "master_to_parquet.py", "orb_to_parquet.py", "requirements.txt", "run.bat",
    "ship_rules.py", "sync_and_run.py", "category_open_items.parquet",
    "Tender_Tool_Product_Persistence_Matrix.json",
)

_RUNTIME_DIRS_LOWER = frozenset(name.lower() for name in PYTHON_RUNTIME_DIRS)
_RUNTIME_FILES_LOWER = frozenset(name.lower() for name in PYTHON_RUNTIME_FILES)
_SHARED_FILES_LOWER = frozenset(name.lower() for name in SHARED_RUNTIME_FILES)
_EXCLUDED_DIRS_LOWER = frozenset(name.lower() for name in EXCLUDE_DIRS)
_EXCLUDED_NAMES_LOWER = frozenset(name.lower() for name in EXCLUDE_NAMES)
_EXCLUDED_PATTERNS_LOWER = tuple(pattern.lower() for pattern in EXCLUDE_FILE_PATTERNS)


def is_excluded_dir(name: str) -> bool:
    """True if a directory with this name is never part of the cache package."""
    return name.lower() in _EXCLUDED_DIRS_LOWER


def is_excluded_file_name(name: str) -> bool:
    """True if a file with this bare name is never part of the cache package."""
    low = name.lower()
    return low in _EXCLUDED_NAMES_LOWER or any(
        fnmatch.fnmatchcase(low, pattern) for pattern in _EXCLUDED_PATTERNS_LOWER
    )


def is_shipped(rel: PurePath) -> bool:
    """True only for an allowlisted PySide runtime file or shared runtime Parquet."""
    parts = PurePath(rel).parts
    if not parts or any(part in {"..", ""} for part in parts):
        return False
    normalized = tuple(part.lower() for part in parts)
    if normalized[0] == "shared":
        return PurePath(rel).as_posix().lower() in _SHARED_FILES_LOWER
    if normalized[0] != "pyside6" or len(parts) < 2:
        return False
    if any(part in _EXCLUDED_DIRS_LOWER for part in normalized[1:-1]):
        return False
    if len(parts) == 2:
        return normalized[1] in _RUNTIME_FILES_LOWER and not is_excluded_file_name(parts[-1])
    return normalized[1] in _RUNTIME_DIRS_LOWER and not is_excluded_file_name(parts[-1])
