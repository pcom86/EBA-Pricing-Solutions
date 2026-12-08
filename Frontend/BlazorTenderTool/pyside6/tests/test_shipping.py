"""Tests for the explicit PySide6 runtime package and cache synchronization."""
import hashlib
import importlib.util
import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path, PurePosixPath, PureWindowsPath

import _support as S


def _load(name, relative):
    source = S.PYTHON_APP_ROOT / relative
    spec = importlib.util.spec_from_file_location(name, source)
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


def test_cache_package_is_an_explicit_runtime_allowlist():
    from tools import build_manifest
    import ship_rules as rules

    shipped = {path.as_posix() for path in build_manifest.shipped_files(S.REPOSITORY_ROOT)}
    manifest = build_manifest.build_manifest(S.REPOSITORY_ROOT)

    assert manifest["file_count"] == len(manifest["files"]) == len(shipped)
    assert set(manifest["files"]) == shipped
    assert all(rules.is_shipped(PurePosixPath(path)) for path in shipped)
    assert all(path.startswith(("pyside6/", "shared/")) for path in shipped)
    assert set(path for path in shipped if path.startswith("shared/")) == set(rules.SHARED_RUNTIME_FILES)
    assert not any(path.startswith(("dotnet/", "docs/", ".migration/", ".github/")) for path in shipped)
    assert not any(
        marker in path.lower()
        for path in shipped
        for marker in ("/tests/", "/tools/", "/scripts/", "test-fixtures/", ".xlsx")
    )
    assert "pyside6/main.py" in shipped
    assert "pyside6/run.bat" not in shipped
    assert "pyside6/sync_and_run.py" not in shipped
    assert "pyside6/manifest.json" not in shipped
    assert "run.bat" not in shipped
    assert "category_open_items.parquet" not in shipped
    assert "cross_field_rules.parquet" not in shipped


def test_windows_launcher_is_only_a_transitional_delegate():
    import ship_rules as rules

    wrapper = (S.REPOSITORY_ROOT / "run.bat").read_text(encoding="utf-8").splitlines()
    meaningful = [line.strip() for line in wrapper if line.strip() and not line.lstrip().startswith("REM")]
    assert meaningful == [
        "@echo off",
        'call "%~dp0pyside6\\run.bat" %*',
        "exit /b %ERRORLEVEL%",
    ]
    assert not rules.is_shipped(PurePosixPath("run.bat"))
    assert not rules.is_shipped(PureWindowsPath("run.bat"))
    app_launcher = (S.PYTHON_APP_ROOT / "run.bat").read_text(encoding="utf-8")
    assert '"!HERE!sync_and_run.py" %*' in app_launcher


def test_manifest_builder_only_accepts_runtime_and_shared_data():
    from tools import build_manifest

    with tempfile.TemporaryDirectory() as temporary:
        root = Path(temporary)
        allowed = (
            "pyside6/main.py",
            "pyside6/core/settings.py",
            "shared/master-data/category/category_fields.parquet",
        )
        excluded = (
            "pyside6/tests/test.py",
            "pyside6/tools/converter.py",
            "pyside6/scripts/capture.py",
            "pyside6/requirements.txt",
            "shared/master-data/category/tender_tool_category_master.xlsx",
            "shared/test-fixtures/sample_state.ttgolden",
            "dotnet/TenderTool.Web/appsettings.json",
            ".migration/current-task.yaml",
            ".github/workflows/check.yml",
            "docs/guide.md",
            "run.bat",
        )
        for relative in allowed + excluded:
            target = root.joinpath(*PurePosixPath(relative).parts)
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(b"synthetic")

        assert {path.as_posix() for path in build_manifest.shipped_files(root)} == set(allowed)


def test_manifest_rejects_unsafe_paths():
    launcher = _load("sync_and_run_manifest_validation", "sync_and_run.py")
    with tempfile.TemporaryDirectory() as temporary:
        path = Path(temporary) / "manifest.json"
        path.write_text(json.dumps({
            "file_count": 1,
            "files": {"../outside.py": "0" * 64},
        }), encoding="utf-8")
        assert launcher.read_manifest(path) is None


def test_sync_stages_only_package_files_and_preserves_cache_user_files():
    launcher = _load("sync_and_run_staging", "sync_and_run.py")
    build_manifest = _load("build_manifest_staging", "tools/build_manifest.py")

    with tempfile.TemporaryDirectory() as temporary:
        root = Path(temporary) / "source"
        app = root / "pyside6"
        (app / "tools").mkdir(parents=True)
        (app / "core").mkdir()
        (root / "shared" / "master-data" / "category").mkdir(parents=True)
        (app / "ship_rules.py").write_bytes((S.PYTHON_APP_ROOT / "ship_rules.py").read_bytes())
        (app / "sync_and_run.py").write_bytes((S.PYTHON_APP_ROOT / "sync_and_run.py").read_bytes())
        (app / "tools" / "build_manifest.py").write_bytes(
            (S.PYTHON_APP_ROOT / "tools" / "build_manifest.py").read_bytes()
        )
        runtime_files = {
            "pyside6/main.py": b"print('synthetic app')\n",
            "pyside6/core/settings.py": b"SETTING = True\n",
            "shared/master-data/category/category_fields.parquet": b"synthetic parquet",
        }
        for relative, content in runtime_files.items():
            path = root.joinpath(*PurePosixPath(relative).parts)
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(content)
        for relative in (
            "pyside6/tests/test_only.py",
            "pyside6/tools/maintenance.py",
            "shared/master-data/category/tender_tool_category_master.xlsx",
            "shared/test-fixtures/sample_state.ttgolden",
            "dotnet/TenderTool.Web/appsettings.json",
            ".migration/current-task.yaml",
            "docs/guide.md",
            "run.bat",
        ):
            path = root.joinpath(*PurePosixPath(relative).parts)
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"not package content")

        manifest = build_manifest.build_manifest(root)
        manifest_path = app / "manifest.json"
        build_manifest.write_atomic(manifest_path, json.dumps(manifest, indent=2))

        cache = Path(temporary) / "home" / "cache"
        cache.mkdir(parents=True)
        (cache / "main.py").write_bytes(b"old app")
        (cache / "core").mkdir()
        (cache / "core" / "settings.py").write_bytes(b"old settings")
        (cache / "notes.txt").write_text("keep this file", encoding="utf-8")
        (cache / "pyside6").mkdir()
        (cache / "pyside6" / "main.py").write_bytes(b"user file at package path")
        (cache / "tests" / "golden").mkdir(parents=True)
        (cache / "tests" / "run_tests.py").write_bytes(b"old tests")
        (cache / "tests" / "golden" / "user.xlsx").write_bytes(b"user workbook")
        old_files = {
            "main.py": hashlib.sha256(b"old app").hexdigest(),
            "core/settings.py": hashlib.sha256(b"old settings").hexdigest(),
        }
        (cache / "manifest.json").write_text(json.dumps({
            "file_count": len(old_files),
            "combined_hash": "legacy",
            "files": old_files,
        }), encoding="utf-8")

        home = cache.parent
        launcher.SOURCE = root
        launcher.SOURCE_MANIFEST = manifest_path
        launcher.LOCAL_HOME = home
        launcher.LOCAL_CACHE = cache
        launcher.RESCUE_ROOT = home / "rescued"
        result = launcher.main(["--sync-only"])

        assert result == 0
        assert not (cache / "main.py").exists()
        assert not (cache / "core").exists()
        assert not (cache / "manifest.json").exists()
        assert (cache / "notes.txt").read_text(encoding="utf-8") == "keep this file"
        assert (cache / "pyside6" / "main.py").read_bytes() == runtime_files["pyside6/main.py"]
        assert (cache / "pyside6" / "manifest.json").is_file()
        assert not (cache / "tests").exists()
        rescued = list((home / "rescued").rglob("*"))
        assert any(path.name == "main.py" and path.read_bytes() == b"user file at package path"
                   for path in rescued if path.is_file())
        assert any(path.name == "user.xlsx" and path.read_bytes() == b"user workbook"
                   for path in rescued if path.is_file())
        cached_files = {
            path.relative_to(cache).as_posix()
            for path in cache.rglob("*")
            if path.is_file()
        }
        assert cached_files == set(runtime_files) | {"pyside6/manifest.json", "notes.txt"}


def test_launcher_and_manifest_tools_work_in_isolated_mode_from_foreign_directory():
    with tempfile.TemporaryDirectory() as temporary:
        root = Path(temporary) / "source"
        app = root / "pyside6"
        (app / "tools").mkdir(parents=True)
        for relative in ("ship_rules.py", "sync_and_run.py"):
            shutil.copy2(S.PYTHON_APP_ROOT / relative, app / relative)
        shutil.copy2(
            S.PYTHON_APP_ROOT / "tools" / "build_manifest.py",
            app / "tools" / "build_manifest.py",
        )
        (app / "main.py").write_text("print('synthetic app')\n", encoding="utf-8")
        (root / "shared" / "master-data" / "category").mkdir(parents=True)
        (root / "shared" / "master-data" / "category" / "category_fields.parquet").write_bytes(b"data")
        for relative in (
            "pyside6/tests/test_only.py",
            "pyside6/tools/maintenance.py",
            "shared/master-data/category/tender_tool_category_master.xlsx",
            "dotnet/project.csproj",
            ".migration/current-task.yaml",
            ".github/workflows/check.yml",
            "docs/guide.md",
        ):
            path = root.joinpath(*PurePosixPath(relative).parts)
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"not package content")

        home = Path(temporary) / "home"
        env = dict(os.environ, TENDERTOOL_HOME=str(home))
        env.pop("PYTHONDONTWRITEBYTECODE", None)
        foreign = Path(tempfile.gettempdir())
        built = subprocess.run(
            [sys.executable, "-I", "-B", str(app / "tools" / "build_manifest.py")],
            cwd=foreign, env=env, capture_output=True, text=True, timeout=300,
        )
        assert built.returncode == 0, built.stderr[-2000:]
        manifest_path = app / "manifest.json"
        data = json.loads(manifest_path.read_text(encoding="utf-8"))
        assert set(data["files"]) == {
            "pyside6/main.py",
            "shared/master-data/category/category_fields.parquet",
        }

        command = [sys.executable, "-I", "-B", str(app / "sync_and_run.py"), "--sync-only"]
        synced = subprocess.run(command, cwd=foreign, env=env, capture_output=True, text=True, timeout=300)
        assert synced.returncode == 0, synced.stdout + synced.stderr
        cache = home / "cache"
        assert (cache / "pyside6" / "manifest.json").read_bytes() == manifest_path.read_bytes()
        cached = {
            path.relative_to(cache).as_posix()
            for path in cache.rglob("*")
            if path.is_file()
        }
        assert cached == set(data["files"]) | {"pyside6/manifest.json"}

        repeated = subprocess.run(command, cwd=foreign, env=env, capture_output=True, text=True, timeout=300)
        assert repeated.returncode == 0 and "up to date" in repeated.stdout
        assert not any(path.name == "__pycache__" for path in root.rglob("__pycache__"))
