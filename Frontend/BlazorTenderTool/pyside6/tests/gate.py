"""
Pre-promotion gate for the explicit pyside6/ + shared/ runtime package.

Stages package files and test-only support separately, builds the manifest from a foreign
working directory, syncs and starts the cached app, then runs tests in the staged tree.
"""
from __future__ import annotations

import argparse
import ast
import importlib.util
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from typing import Callable, List, Optional, Tuple

DEFAULT_ROOT = Path(__file__).resolve().parents[2]
STARTUP_SECONDS = 4000
SUSPICIOUS = ("_dev", "backup", ".bak", "retired")
TEST_SUPPORT_PATHS = (
    "pyside6/sync_and_run.py",
    "pyside6/ship_rules.py",
    "pyside6/run.bat",
    "pyside6/check_deps.py",
    "pyside6/requirements.txt",
    "pyside6/tests",
    "pyside6/tools",
    "shared/test-fixtures",
    "shared/master-data/category/tender_tool_category_master.xlsx",
    "dotnet/TenderTool.Domain/Products",
    "run.bat",
)


class GateFailure(Exception):
    """A gate stage failed; the message is the reason."""


def _load_ship_rules(root: Path):
    spec = importlib.util.spec_from_file_location(
        "ship_rules_gate", root / "pyside6" / "ship_rules.py"
    )
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def _run(cmd: List[str], cwd: Path, env: dict, timeout: int) -> subprocess.CompletedProcess:
    try:
        return subprocess.run(cmd, cwd=str(cwd), env=env, capture_output=True, text=True,
                              encoding="utf-8", errors="replace", timeout=timeout)
    except subprocess.TimeoutExpired as exc:
        raise GateFailure(f"timed out after {timeout}s: {' '.join(cmd)}") from exc


def _tail(text: str, n: int = 20) -> str:
    return "\n".join((text or "").strip().splitlines()[-n:])


def _copy_file(source: Path, target: Path) -> int:
    if not source.is_file():
        raise GateFailure(f"required test support is missing: {source}")
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(source, target)
    return 1


def _copy_tree(source: Path, target: Path) -> int:
    if not source.is_dir():
        raise GateFailure(f"required test support is missing: {source}")
    shutil.copytree(source, target, dirs_exist_ok=True)
    return sum(1 for path in target.rglob("*") if path.is_file())


class Gate:
    def __init__(self, root: Path, keep: bool, skip_tests: bool) -> None:
        self.root = root
        self.keep = keep
        self.skip_tests = skip_tests
        self.work = Path(tempfile.mkdtemp(prefix="tt_gate_"))
        self.stage = self.work / "package"
        self.home = self.work / "home"
        self.elsewhere = self.work / "elsewhere"
        self.elsewhere.mkdir()
        self.rules = _load_ship_rules(root)
        self.results: List[Tuple[str, bool, str]] = []

    def env(self, **extra: str) -> dict:
        env = os.environ.copy()
        env.update({"TENDERTOOL_HOME": str(self.home), "TENDERTOOL_LAN_AUDIT_DIR": "off",
                    "QT_QPA_PLATFORM": "offscreen", "PYTHONDONTWRITEBYTECODE": "1",
                    "PYTHONIOENCODING": "utf-8"})
        env.update(extra)
        return env

    def static(self) -> str:
        shipped, bad_names, errors = 0, [], []
        for dirpath, dirnames, filenames in os.walk(self.root):
            dirnames[:] = [name for name in dirnames if not self.rules.is_excluded_dir(name)]
            for name in filenames:
                relative = (Path(dirpath) / name).relative_to(self.root)
                if not self.rules.is_shipped(relative):
                    continue
                shipped += 1
                if any(marker in name.lower() for marker in SUSPICIOUS):
                    bad_names.append(relative.as_posix())
                if relative.suffix.lower() == ".py":
                    try:
                        ast.parse((self.root / relative).read_bytes().decode("utf-8-sig"),
                                  filename=str(relative))
                    except (SyntaxError, UnicodeDecodeError) as exc:
                        errors.append(f"{relative.as_posix()}: {exc}")
        if errors:
            raise GateFailure("files do not parse:\n  " + "\n  ".join(errors))
        if bad_names:
            raise GateFailure("shipped files look like DEV/BACKUP copies:\n  " + "\n  ".join(bad_names))
        return f"{shipped} allowlisted files, all .py parse"

    def stage_tree(self) -> str:
        count = 0
        for dirpath, dirnames, filenames in os.walk(self.root):
            here = Path(dirpath)
            dirnames[:] = [name for name in dirnames if not self.rules.is_excluded_dir(name)]
            for name in filenames:
                source = here / name
                relative = source.relative_to(self.root)
                if self.rules.is_shipped(relative):
                    count += _copy_file(source, self.stage / relative)

        for item in TEST_SUPPORT_PATHS:
            source = self.root / item
            target = self.stage / item
            if source.is_dir():
                count += _copy_tree(source, target)
            elif source.is_file():
                count += _copy_file(source, target)
            else:
                raise GateFailure(f"required staged path is missing: {source}")
        return f"{count} package and test-support files staged in {self.stage}"

    def manifest(self) -> str:
        builder = self.stage / "pyside6" / "tools" / "build_manifest.py"
        r = _run([sys.executable, "-I", "-B", str(builder)], self.elsewhere, self.env(), 900)
        if r.returncode != 0:
            raise GateFailure(f"build_manifest.py exited {r.returncode}\n{_tail(r.stderr)}")
        manifest_path = self.stage / "pyside6" / "manifest.json"
        data = json.loads(manifest_path.read_text(encoding="utf-8"))
        listed = set(data.get("files", {}))
        actual = {
            path.relative_to(self.stage).as_posix()
            for path in self.stage.rglob("*")
            if path.is_file() and self.rules.is_shipped(path.relative_to(self.stage))
        }
        if listed != actual:
            raise GateFailure(
                f"manifest/package mismatch: missing={sorted(actual - listed)[:8]}, "
                f"extra={sorted(listed - actual)[:8]}"
            )
        return f"{data['file_count']} files, combined_hash {data['combined_hash'][:16]}"

    def launcher(self) -> str:
        launcher = self.stage / "pyside6" / "sync_and_run.py"
        cmd = [sys.executable, "-I", "-B", str(launcher), "--sync-only"]
        r = _run(cmd, self.elsewhere, self.env(), 1800)
        cache = self.home / "cache"
        if r.returncode != 0:
            raise GateFailure(f"sync exited {r.returncode}\n{_tail(r.stdout + r.stderr)}")
        manifest = self.stage / "pyside6" / "manifest.json"
        cached_manifest = cache / "pyside6" / "manifest.json"
        if not cached_manifest.exists() or cached_manifest.read_bytes() != manifest.read_bytes():
            raise GateFailure("cache was not stamped with the staged manifest\n" + _tail(r.stdout))
        expected = set(json.loads(manifest.read_text(encoding="utf-8"))["files"])
        actual = {
            path.relative_to(cache).as_posix()
            for path in cache.rglob("*")
            if path.is_file() and path != cached_manifest
        }
        if actual != expected:
            raise GateFailure(
                f"cache contains non-package files: {sorted(actual - expected)[:8]}"
            )
        r2 = _run(cmd, self.elsewhere, self.env(), 600)
        if r2.returncode != 0 or "up to date" not in r2.stdout:
            raise GateFailure("second launch did not report 'up to date'\n" + _tail(r2.stdout + r2.stderr))
        return "manifest-only sync from a foreign folder; cache contains package files only"

    def startup(self) -> str:
        cache = self.home / "cache"
        script = self.work / "startup_smoke.py"
        app_root = cache / "pyside6"
        script.write_text(
            "import sys\n"
            f"sys.path.insert(0, {str(app_root)!r})\n"
            "from PySide6.QtCore import QTimer\n"
            "from PySide6.QtWidgets import QApplication\n"
            "_orig = QApplication.exec\n"
            "def _exec(*args):\n"
            f"    QTimer.singleShot({STARTUP_SECONDS}, QApplication.quit)\n"
            "    return _orig()\n"
            "QApplication.exec = _exec\n"
            "import main\n"
            "rc = main.main()\n"
            "print(f'MAIN_RC={rc!r}', flush=True)\n"
            "sys.exit(0 if rc == 0 else 1)\n", encoding="utf-8")
        before = set((self.home / "logs").glob("tendertool_*.log")) \
            if (self.home / "logs").exists() else set()
        r = _run([sys.executable, "-B", str(script)], cache,
                 self.env(TENDERTOOL_SOURCE_ROOT=str(self.stage)), 300)
        logs = sorted(
            set((self.home / "logs").glob("tendertool_*.log")) - before,
            key=lambda path: path.stat().st_mtime,
        )
        text = logs[-1].read_text(encoding="utf-8", errors="replace") if logs else ""
        errors = [line for line in text.splitlines() if " ERROR " in line or " CRITICAL " in line]
        if r.returncode != 0 or "Tender Tool exited with code 0" not in text or errors \
                or "Uncaught exception" in text:
            raise GateFailure(f"rc={r.returncode}\n" + "\n".join(errors[:10]) + "\n" + _tail(r.stderr or text))
        qt_warnings = sum(" qt: " in line for line in text.splitlines())
        return f"clean start/exit from the cache ({qt_warnings} Qt warning line(s) logged)"

    def tests(self) -> str:
        if self.skip_tests:
            return "skipped (--skip-tests)"
        runner = self.stage / "pyside6" / "tests" / "run_tests.py"
        r = subprocess.run([sys.executable, "-B", str(runner)], cwd=str(self.elsewhere),
                           env=self.env(), text=True, encoding="utf-8", errors="replace",
                           capture_output=True, timeout=3600)
        print("      " + "\n      ".join(r.stdout.rstrip().splitlines()))
        if r.returncode != 0:
            raise GateFailure(f"test suite exited {r.returncode}\n{_tail(r.stderr)}")
        return "all tests passed in the staged verification tree"

    def run(self) -> int:
        stages: List[Tuple[str, Callable[[], str]]] = [
            ("static", self.static), ("stage", self.stage_tree), ("manifest", self.manifest),
            ("launcher", self.launcher), ("startup", self.startup), ("tests", self.tests)]
        print(f"Tender Tool pre-promotion gate\n  root : {self.root}\n  work : {self.work}")
        ok = True
        for name, function in stages:
            started = time.perf_counter()
            print(f"\n[{name}]", flush=True)
            try:
                detail = function()
                print(f"  PASS  {detail}  ({time.perf_counter() - started:.1f}s)")
                self.results.append((name, True, detail))
            except (GateFailure, OSError, ValueError) as exc:
                print(f"  FAIL  {exc}")
                self.results.append((name, False, str(exc)))
                ok = False
                break
        print("\nGATE " + ("PASSED" if ok else "FAILED") + "".join(
            f"\n  {'PASS' if passed else 'FAIL'}  {name}" for name, passed, _ in self.results))
        if self.keep or not ok:
            print(f"  work folder kept: {self.work}")
        else:
            shutil.rmtree(self.work, ignore_errors=True)
        return 0 if ok else 1


def main(argv: Optional[List[str]] = None) -> int:
    parser = argparse.ArgumentParser(description="Tender Tool pre-promotion gate.")
    parser.add_argument("--root", type=Path, default=DEFAULT_ROOT, help="repository tree to check")
    parser.add_argument("--keep", action="store_true", help="keep the work folder")
    parser.add_argument("--skip-tests", action="store_true", help="skip the unit-test stage")
    args = parser.parse_args(argv)
    root = Path(os.path.abspath(args.root))
    if not (root / "pyside6" / "main.py").exists() \
            or not (root / "pyside6" / "ship_rules.py").exists():
        print(f"{root} does not look like a Tender Tool repository tree")
        return 2
    return Gate(root, args.keep, args.skip_tests).run()


if __name__ == "__main__":
    sys.exit(main())
