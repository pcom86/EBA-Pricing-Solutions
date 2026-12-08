"""
tests/run_tests.py
------------------
Standard-library test runner for the Tender Tool (pytest is not required; every test module
is also pytest-compatible if it is ever installed).

Each tests/test_*.py file runs in its OWN subprocess, from a throw-away working folder, with
an isolated TENDERTOOL_HOME, the LAN audit copy switched off and Qt in offscreen mode, so a
test can never touch the user's autosaves, logs, cache or the J: Autosave Audit folder.

Per file, module-level functions named test_* run in source order. A file without any
(script-style, e.g. test_restructure.py) passes if it imports cleanly AND prints no line
starting with "FAIL" - its own PASS/FAIL printer never set an exit code before.
unittest.SkipTest (tests._support.Skip) marks a test as skipped.
Files whose name contains "_dev" or "_backup_" are never collected.

Usage
    python tests/run_tests.py                     run everything
    python tests/run_tests.py -k golden           only files whose name contains "golden"
    python tests/run_tests.py --file PATH         one file
    python tests/run_tests.py --update-golden     (re)write tests/golden/*.json
    python tests/run_tests.py --json report.json  also write a machine-readable report
Exit code: 0 = no failures (skips allowed), 1 = failures, 2 = nothing collected / bad usage.
"""
from __future__ import annotations

import argparse
import importlib.util
import inspect
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import traceback
import unittest
from pathlib import Path
from typing import Dict, List, Optional

TESTS_DIR = Path(__file__).resolve().parent
PYTHON_APP_ROOT = TESTS_DIR.parent
REPOSITORY_ROOT = PYTHON_APP_ROOT.parent
SHARED_ROOT = REPOSITORY_ROOT / "shared"
RESULT_TAG = "##TT-RESULT "
FILE_TIMEOUT_S = 900
EXCLUDED_MARKERS = ("_dev", "_backup_")


def discover(keyword: Optional[str] = None) -> List[Path]:
    files = []
    for path in sorted(TESTS_DIR.glob("test_*.py")):
        low = path.name.lower()
        if any(marker in low for marker in EXCLUDED_MARKERS):
            continue
        if keyword and keyword.lower() not in low:
            continue
        files.append(path)
    return files


# ── child process: run one file ──────────────────────────────────────────────

class _Tee(io.TextIOBase):
    """Pass-through stdout that also remembers what was printed."""

    def __init__(self, stream) -> None:
        super().__init__()
        self._stream = stream
        self._parts: List[str] = []

    def writable(self) -> bool:
        return True

    def write(self, text: str) -> int:
        self._parts.append(text)
        self._stream.write(text)
        return len(text)

    def flush(self) -> None:
        self._stream.flush()

    def mark(self) -> int:
        return len(self._parts)

    def lines_since(self, mark: int = 0) -> List[str]:
        return "".join(self._parts[mark:]).splitlines()


def _emit(record: Dict) -> None:
    sys.__stdout__.write(RESULT_TAG + json.dumps(record) + "\n")
    sys.__stdout__.flush()


def _run_one(path: Path) -> int:
    for entry in (str(TESTS_DIR), str(PYTHON_APP_ROOT)):
        if entry not in sys.path:
            sys.path.insert(0, entry)
    tee = _Tee(sys.stdout)
    sys.stdout = tee
    name = "tt_test_" + path.stem
    started = time.perf_counter()
    try:
        spec = importlib.util.spec_from_file_location(name, path)
        module = importlib.util.module_from_spec(spec)
        sys.modules[name] = module
        spec.loader.exec_module(module)
    except unittest.SkipTest as exc:
        _emit(dict(test="<module>", status="SKIP", detail=str(exc), seconds=time.perf_counter() - started))
        return 0
    except BaseException:  # import-time failure of the test file itself
        _emit(dict(test="<module>", status="FAIL", detail=traceback.format_exc(),
                   seconds=time.perf_counter() - started))
        return 1

    tests = sorted(((fn.__code__.co_firstlineno, n, fn) for n, fn in vars(module).items()
                    if n.startswith("test") and inspect.isfunction(fn) and fn.__module__ == name),
                   key=lambda item: item[0])
    if not tests:
        fails = [line for line in tee.lines_since() if line.lstrip().startswith("FAIL")]
        _emit(dict(test="<script>", status="FAIL" if fails else "PASS", detail="\n".join(fails[:30]),
                   seconds=time.perf_counter() - started))
        return 1 if fails else 0

    failed = 0
    for _line, test_name, fn in tests:
        required = [p for p in inspect.signature(fn).parameters.values()
                    if p.default is inspect.Parameter.empty
                    and p.kind in (p.POSITIONAL_ONLY, p.POSITIONAL_OR_KEYWORD)]
        t0 = time.perf_counter()
        if required:
            _emit(dict(test=test_name, status="SKIP", detail="needs pytest fixtures", seconds=0.0))
            continue
        try:
            fn()
            status, detail = "PASS", ""
        except unittest.SkipTest as exc:
            status, detail = "SKIP", str(exc)
        except KeyboardInterrupt:
            raise
        except BaseException:  # assertion or crash inside the test: report and continue
            status, detail = "FAIL", traceback.format_exc()
            failed += 1
        _emit(dict(test=test_name, status=status, detail=detail, seconds=time.perf_counter() - t0))
    return 1 if failed else 0


def _qt_teardown() -> None:
    """Close windows and flush deferred deletions before exiting. Without this, a file that
    opens real dialogs can crash at exit with a native fail-fast (0xC0000409) even though
    every test passed, because Qt destroys objects whose deleteLater() is still pending."""
    widgets = sys.modules.get("PySide6.QtWidgets")
    if widgets is None:
        return
    app = widgets.QApplication.instance()
    if app is None:
        return
    from PySide6.QtCore import QCoreApplication, QEvent
    app.closeAllWindows()
    for _ in range(3):
        QCoreApplication.sendPostedEvents(None, QEvent.Type.DeferredDelete)
        app.processEvents()


def _child_main(path: Path) -> None:
    import faulthandler
    faulthandler.enable(all_threads=True)
    code = 1
    try:
        code = _run_one(path)
    finally:
        try:
            _qt_teardown()
        except Exception as exc:  # teardown must never mask the test outcome
            sys.__stderr__.write(f"[run_tests] Qt teardown failed: {exc!r}\n")
        try:
            sys.stdout.flush()
            import logging
            logging.shutdown()
        finally:
            os._exit(code)   # skip interpreter/Qt teardown, which can crash on Windows


# ── parent process ───────────────────────────────────────────────────────────

def _run_file(path: Path, update: bool, artifacts: Path) -> List[Dict]:
    home = Path(tempfile.mkdtemp(prefix="tt_test_home_"))
    cwd = Path(tempfile.mkdtemp(prefix="tt_test_cwd_"))
    env = os.environ.copy()
    env.update({"TENDERTOOL_HOME": str(home), "TT_TEST_ISOLATED": "1",
                "TENDERTOOL_LAN_AUDIT_DIR": "off", "QT_QPA_PLATFORM": "offscreen",
                "PYTHONDONTWRITEBYTECODE": "1", "PYTHONIOENCODING": "utf-8",
                "TT_TEST_ARTIFACTS": str(artifacts)})
    if update:
        env["TT_UPDATE_GOLDEN"] = "1"
    else:
        env.pop("TT_UPDATE_GOLDEN", None)
    # No -I: PySide6 may live in the user site-packages, which -I would hide.
    cmd = [sys.executable, "-B", "-X", "utf8", os.path.abspath(__file__), "--one", str(path)]
    try:
        proc = subprocess.run(cmd, cwd=str(cwd), env=env, capture_output=True, text=True,
                              encoding="utf-8", errors="replace", timeout=FILE_TIMEOUT_S)
    except subprocess.TimeoutExpired:
        return [dict(file=path.name, test="<file>", status="FAIL",
                     detail=f"timed out after {FILE_TIMEOUT_S}s", seconds=float(FILE_TIMEOUT_S))]
    finally:
        shutil.rmtree(home, ignore_errors=True)
        shutil.rmtree(cwd, ignore_errors=True)
    results = []
    for line in proc.stdout.splitlines():
        if line.startswith(RESULT_TAG):
            record = json.loads(line[len(RESULT_TAG):])
            record["file"] = path.name
            results.append(record)
    failed_inside = any(r["status"] == "FAIL" for r in results)
    if proc.returncode != 0 and not failed_inside:
        tail = "\n".join((proc.stderr or "").strip().splitlines()[-40:]) or "<no stderr>"
        results.append(dict(file=path.name, test="<process>", status="FAIL",
                            detail=f"exit code {proc.returncode}\n{tail}", seconds=0.0))
    if not results:
        results.append(dict(file=path.name, test="<process>", status="FAIL",
                            detail="no results reported\n" + (proc.stderr or "")[-3000:], seconds=0.0))
    return results


def run_all(files: List[Path], update: bool = False, json_out: Optional[Path] = None) -> int:
    artifacts = Path(tempfile.mkdtemp(prefix="tt_test_artifacts_"))
    print(f"Tender Tool tests: {len(files)} file(s) under {TESTS_DIR}"
          + ("   [UPDATING GOLDEN FILES]" if update else ""))
    all_results: List[Dict] = []
    started = time.perf_counter()
    for path in files:
        results = _run_file(path, update, artifacts)
        all_results.extend(results)
        for r in results:
            print(f"  {r['status']:<4}  {path.name}::{r['test']}  ({r.get('seconds', 0):.2f}s)"
                  + (f"  {r['detail'].splitlines()[0][:110]}" if r["status"] == "SKIP" and r["detail"] else ""))
            if r["status"] == "FAIL" and r.get("detail"):
                print("        " + "\n        ".join(r["detail"].rstrip().splitlines()[-30:]))
    counts = {s: sum(r["status"] == s for r in all_results) for s in ("PASS", "SKIP", "FAIL")}
    print(f"\n  {len(all_results)} result(s): {counts['PASS']} pass, {counts['SKIP']} skip, "
          f"{counts['FAIL']} fail   [{time.perf_counter() - started:.1f}s]")
    if counts["FAIL"] and any(artifacts.iterdir()):
        print(f"  golden mismatch dumps: {artifacts}")
    else:
        shutil.rmtree(artifacts, ignore_errors=True)
    if json_out is not None:
        json_out.write_text(json.dumps(dict(counts=counts, results=all_results), indent=1), encoding="utf-8")
    return 1 if counts["FAIL"] else 0


def main(argv: Optional[List[str]] = None) -> int:
    parser = argparse.ArgumentParser(description="Run the Tender Tool test suite.")
    parser.add_argument("-k", dest="keyword", help="only files whose name contains this text")
    parser.add_argument("--file", type=Path, help="run a single test file")
    parser.add_argument("--update-golden", action="store_true", help="(re)write tests/golden/*.json")
    parser.add_argument("--json", type=Path, help="write a JSON report here")
    parser.add_argument("--one", type=Path, help=argparse.SUPPRESS)
    args = parser.parse_args(argv)
    if args.one is not None:
        _child_main(args.one.resolve())
    files = [args.file.resolve()] if args.file else discover(args.keyword)
    if not files:
        print("No test files collected.")
        return 2
    return run_all(files, update=args.update_golden, json_out=args.json)


if __name__ == "__main__":
    sys.exit(main())
