"""Infrastructure tests (no Qt): settings, logging hooks, autosave, ship rules, manifest hash,
census CSV reader, tender-JSON shape validation, master-data date bounds, the save-format
class registry and error chaining. Pins the behaviour delivered by audit batches 1 and 2."""
import os
import sys
import _support as S

import io
import json
import logging
import subprocess
import threading
import time
import zipfile
from datetime import date
from pathlib import Path, PurePosixPath

LEGACY_SOURCE = Path(r"J:\Product & Client Solutions\Toolbox\Calculators\Business Tools\Tender Summary"
                     r"\Email Summary Dev\Python app\tender_tool v7\tender_tool")
_LOG_PATHS = None


def _boom(*_args, **_kwargs):
    raise TypeError("test-boom")


def _logging():
    global _LOG_PATHS
    if _LOG_PATHS is None:
        from core import logging_setup as L
        from core.settings import get_settings
        _LOG_PATHS = L.configure_logging(get_settings().log_dir, level=logging.DEBUG, console=False)
        L.install_exception_hooks()
    return _LOG_PATHS


def _autosave():
    from dataio import autosave as A
    A.LAN_AUDIT_DIR = S.HOME / "lan"
    return A


def _state():
    from core.app_state import SchemeState
    return SchemeState()


# ── settings ─────────────────────────────────────────────────────────────────

def test_settings_defaults_use_local_project_root():
    from core import settings

    s = settings.load_settings({
        "LOCALAPPDATA": r"C:\Users\someone\AppData\Local"
    })

    expected_source = S.REPOSITORY_ROOT

    assert s.autosave_dir == Path(
        r"C:\Users\someone\AppData\Local\TenderTool\autosave"
    ), s.autosave_dir

    assert s.log_dir == Path(
        r"C:\Users\someone\AppData\Local\TenderTool\logs"
    ), s.log_dir

    assert s.source_root == expected_source, s.source_root
    assert s.lan_audit_dir == expected_source / "Autosave Audit", s.lan_audit_dir


def test_settings_overrides_and_invalid_values():
    from core import settings
    assert settings.load_settings({"TENDERTOOL_LAN_AUDIT_DIR": "off"}).lan_audit_dir is None
    s = settings.load_settings({"TENDERTOOL_SOURCE_ROOT": r"D:\src"})
    assert s.lan_audit_dir == Path(r"D:\src\Autosave Audit")
    for bad in ({"TENDERTOOL_HOME": r"relative\path"}, {"TENDERTOOL_LAN_AUDIT_DIR": "rel"}):
        try:
            settings.load_settings(bad)
        except settings.SettingsError:
            continue
        raise AssertionError(f"accepted {bad}")
    s = settings.load_settings({"TENDERTOOL_LOG_LEVEL": "loud"})
    assert s.log_level == logging.INFO and s.notes


# ── logging hooks ────────────────────────────────────────────────────────────

def test_uncaught_errors_in_threads_and_main_are_logged_and_notified():
    from core import logging_setup as L
    paths = _logging()
    seen = []
    L.set_error_notifier(lambda t, e, tb, origin: seen.append((t.__name__, origin)))
    try:
        worker = threading.Thread(target=lambda: 1 / 0, name="suite-worker")
        worker.start()
        worker.join()
        sys.excepthook(ValueError, ValueError("suite-main"), None)
    finally:
        L.set_error_notifier(None)
    assert ("ZeroDivisionError", "thread 'suite-worker'") in seen, seen
    assert ("ValueError", "main thread") in seen, seen
    crash = paths.crash_log.read_text(encoding="utf-8")
    assert "suite-worker" in crash and "suite-main" in crash


def test_keyboard_interrupt_is_not_reported():
    from core import logging_setup as L
    _logging()
    seen = []
    L.set_error_notifier(lambda *a: seen.append(a))
    try:
        L._sys_excepthook(KeyboardInterrupt, KeyboardInterrupt(), None)
    finally:
        L.set_error_notifier(None)
    assert not seen


# ── autosave ─────────────────────────────────────────────────────────────────

def test_autosave_round_trip_and_lan_copy_identical():
    A = _autosave()
    state = _state()
    path = A.write_autosave(state)
    assert A.push_to_lan_blocking(timeout_seconds=15) is True
    assert (A.LAN_AUDIT_DIR / path.name).read_bytes() == path.read_bytes()
    assert type(A.load_autosave(path)).__name__ == "SchemeState"
    A.clear_autosave()


def test_autosave_rejects_oversized_file_before_opening_it():
    from unittest.mock import patch
    A = _autosave()
    path = S.scratch_dir() / "oversized.ttsave"
    with path.open("wb") as stream:
        stream.truncate(10 * 1024 * 1024 + 1)
    original_open = Path.open

    def guarded_open(candidate, *args, **kwargs):
        if candidate == path:
            raise AssertionError("oversized file was opened")
        return original_open(candidate, *args, **kwargs)

    with patch.object(Path, "open", guarded_open):
        try:
            A.load_autosave(path)
        except ValueError as exc:
            assert "too large" in str(exc).lower()
        else:
            raise AssertionError("oversized autosave loaded")
    assert path.stat().st_size == 10 * 1024 * 1024 + 1


def test_autosave_size_limit_is_inclusive():
    A = _autosave()
    path = S.scratch_dir() / "boundary.ttsave"
    data = io.BytesIO(A.save_state_bytes(_state()))
    with zipfile.ZipFile(data, "a") as archive:
        archive.writestr("extra/first", b"x" * (5 * 1024 * 1024))
    prefix = data.getvalue()
    trial = io.BytesIO(prefix)
    with zipfile.ZipFile(trial, "a") as archive:
        archive.writestr("extra/second", b"")
    remainder = 10 * 1024 * 1024 - len(trial.getvalue())
    assert 0 < remainder <= 5 * 1024 * 1024
    data = io.BytesIO(prefix)
    with zipfile.ZipFile(data, "a") as archive:
        archive.writestr("extra/second", b"x" * remainder)
    assert len(data.getvalue()) == 10 * 1024 * 1024
    path.write_bytes(data.getvalue())
    assert type(A.load_autosave(path)).__name__ == "SchemeState"


def test_autosave_rejects_file_that_grows_after_size_check():
    from types import SimpleNamespace
    from unittest.mock import patch
    A = _autosave()
    path = S.scratch_dir() / "growing.ttsave"
    with path.open("wb") as stream:
        stream.truncate(10 * 1024 * 1024 + 1)
    original_stat = Path.stat

    def stale_stat(candidate, *args, **kwargs):
        if candidate == path:
            return SimpleNamespace(st_size=1)
        return original_stat(candidate, *args, **kwargs)

    with patch.object(Path, "stat", stale_stat):
        try:
            A.load_autosave(path)
        except ValueError as exc:
            assert "too large" in str(exc).lower()
        else:
            raise AssertionError("growing autosave loaded")


def test_autosave_burst_uses_one_worker_and_latest_wins():
    A = _autosave()
    for i in range(40):
        data = f"burst-{i}".encode()
        path = A._write_local(data)
        A._PUSHER.submit(path.name, data)
    assert A.push_to_lan_blocking(timeout_seconds=15) is True
    assert (A.LAN_AUDIT_DIR / path.name).read_bytes() == b"burst-39"
    assert len([t for t in threading.enumerate() if t.name == "autosave-lan-push"]) == 1
    A.clear_autosave()


def test_autosave_serialiser_failure_is_typed_and_keeps_previous_file():
    A = _autosave()
    path = A._write_local(b"good")
    original, A.save_state_bytes = A.save_state_bytes, _boom
    try:
        A.write_autosave(object())
        raise AssertionError("no AutosaveError raised")
    except A.AutosaveError as exc:
        assert isinstance(exc.__cause__, TypeError)
    finally:
        A.save_state_bytes = original
    assert path.read_bytes() == b"good"
    A.clear_autosave()


def test_autosave_of_a_running_session_is_never_offered_for_recovery():
    A = _autosave()
    sid = "suitelive001"
    other = A._local_autosave_dir() / A._filename_for(sid)
    other.write_bytes(b"x")
    code = (f"import sys,time; sys.path.insert(0, {str(S.PYTHON_APP_ROOT)!r}); from dataio import autosave as A; "
            f"A._SESSION_ID={sid!r}; A._acquire_session_lock(); print('LOCKED', flush=True); time.sleep(6)")
    child = subprocess.Popen([sys.executable, "-B", "-c", code], stdout=subprocess.PIPE, text=True,
                             env=os.environ.copy())
    try:
        assert child.stdout.readline().strip() == "LOCKED"
        assert other not in A.list_recoverable_autosaves(), "running session offered for recovery"
        assert A.archive_autosave(other) is None, "running session archived"
    finally:
        child.wait(timeout=60)
    assert other in A.list_recoverable_autosaves(), "ended session not offered"
    archived = A.archive_autosave(other)
    assert archived is not None and archived.exists() and not other.exists()
    assert not A._lock_path_for(other).exists()


def test_autosave_lan_outage_never_raises():
    A = _autosave()
    blocker = S.scratch_dir() / "blocker_file"
    blocker.write_bytes(b"")
    original, A.LAN_AUDIT_DIR = A.LAN_AUDIT_DIR, blocker / "sub"
    try:
        A._write_local(b"lan-down")
        assert A.push_to_lan_blocking(timeout_seconds=10) is False
    finally:
        A.LAN_AUDIT_DIR = original
        A.clear_autosave()


# ── shipping / manifest ──────────────────────────────────────────────────────

def test_ship_rules_exclude_dev_backup_and_user_documents():
    import ship_rules as R
    for rel in (
        "pyside6/ui/x_dev_pills.py", "pyside6/orb_card_BACKUP_agebands_1.py",
        "pyside6/a.ttsave", "pyside6/b.ctr", "pyside6/backup/c.py",
        "pyside6/tests/t_dev.py", "pyside6/x.py.bak_1", "pyside6/manifest.json",
        "shared/test-fixtures/sample_state.ttgolden", "shared/master-data/category/source.xlsx",
        "manifest.json", "notes.md",
    ):
        assert not R.is_shipped(PurePosixPath(rel)), rel
    for rel in (
        "pyside6/main.py", "pyside6/ui/copy_targets_dialog.py",
        "pyside6/rules/validation.py", "pyside6/core/settings.py",
        "shared/master-data/category/category_fields.parquet",
    ):
        assert R.is_shipped(PurePosixPath(rel)), rel


def test_manifest_combined_hash_covers_paths():
    from tools import build_manifest as B
    assert B.combined_hash({"a.py": "1", "b.py": "2"}) != B.combined_hash({"a.py": "2", "b.py": "1"})
    assert B.combined_hash({"a.py": "1"}) != B.combined_hash({"b.py": "1"})


def test_every_runtime_import_resolves_to_a_shipped_file():
    """A module the app imports must never be excluded by the ship rules (the batch-2 lesson)."""
    import ast
    import ship_rules as R

    def local_file(dotted):
        path = S.PYTHON_APP_ROOT.joinpath(*dotted.split("."))
        for candidate in (path.with_suffix(".py"), path / "__init__.py"):
            if candidate.exists():
                return candidate.relative_to(S.PYTHON_APP_ROOT)
        return None

    problems = set()
    for path in S.PYTHON_APP_ROOT.rglob("*.py"):
        relative = PurePosixPath("pyside6", *path.relative_to(S.PYTHON_APP_ROOT).parts)
        if not R.is_shipped(relative) or "__pycache__" in relative.parts:
            continue
        tree = ast.parse(path.read_bytes().decode("utf-8-sig"))
        for node in ast.walk(tree):
            names = []
            if isinstance(node, ast.Import):
                names = [a.name for a in node.names]
            elif isinstance(node, ast.ImportFrom) and not node.level and node.module:
                names = [node.module] + [f"{node.module}.{a.name}" for a in node.names]
            for dotted in names:
                target = local_file(dotted)
                package_target = PurePosixPath("pyside6", *target.parts) if target is not None else None
                if package_target is not None and not R.is_shipped(package_target):
                    problems.add(
                        f"{relative.as_posix()} imports {dotted} -> "
                        f"{package_target.as_posix()} (not shipped)"
                    )
    assert not problems, sorted(problems)


# ── census CSV ───────────────────────────────────────────────────────────────

def test_census_csv_handles_cp1252_bom_header_and_blank_lines():
    from dataio import census_csv as C
    p = S.scratch_dir() / "c.csv"
    p.write_bytes("Member name,Gender\r\nZo\xeb,F\r\n,\r\n\r\nBob,M\r\n".encode("cp1252"))
    r = C.read_census_csv(p)
    assert r.encoding == "cp1252" and r.header_skipped and r.blank_rows_skipped == 2, r
    assert [n for n, _ in r.rows] == [2, 5] and r.rows[0][1][0] == "Zo\xeb", r.rows
    p.write_bytes("\ufeffGender,DOB\nM,1990-01-01\n".encode("utf-8"))
    r = C.read_census_csv(p)
    assert r.encoding == "utf-8-sig" and r.header_skipped and len(r.rows) == 1


def test_census_csv_errors_are_typed():
    from dataio import census_csv as C
    try:
        C.read_census_csv(S.HOME / "missing.csv")
        raise AssertionError("missing file accepted")
    except C.CensusCsvError as exc:
        assert isinstance(exc.__cause__, OSError)


# ── tender JSON ──────────────────────────────────────────────────────────────

def test_tender_json_rejects_bad_shapes_with_named_keys():
    from dataio.importer import import_tender_json
    for bad, key in (({"category_tiles": ["GLA"]}, "category_tiles"),
                     ({"category_tiles": {"x": 1}}, "category_tiles"),
                     ({"client": [1]}, "client"),
                     ({"category_tiles": [{"product": {"x": 1}}]}, "product"),
                     ({"quote_variations_requested": ["Q1"]}, "quote_variations_requested"),
                     ({"category_tiles": [{"product": "GLA", "suggested_quote_ids": [0]}]}, "suggested_quote_ids")):
        try:
            import_tender_json(json.dumps(bad))
        except ValueError as exc:
            assert key in str(exc), (key, str(exc))
            continue
        raise AssertionError(f"accepted {bad}")


def test_tender_json_normalises_text_quote_ids():
    from dataio.importer import SAMPLE_JSON, import_tender_json
    root = json.loads(SAMPLE_JSON) if isinstance(SAMPLE_JSON, str) else dict(SAMPLE_JSON)
    tiles = root.get("category_tiles") or []
    if not tiles:
        raise S.Skip("SAMPLE_JSON has no tiles")
    for raw, expected in (("1, 2", [1, 2]), (["2"], [2]), ([3.0, "3"], [3])):
        tile = dict(tiles[0], suggested_quote_ids=raw)
        imp = import_tender_json(json.dumps({**root, "category_tiles": [tile]}))
        assert imp.summary["tiles"][0]["suggested_quote_ids"] == expected, (raw, imp.summary["tiles"][0])


# ── master data / persistence ────────────────────────────────────────────────

def test_field_min_date_formats_and_bad_values_logged_once():
    import rules.scheme_master_data as SMD
    saved = dict(SMD._FIELDS)
    try:
        SMD._FIELDS.update({"_a": {"min_value": "2022-01-01 00:00:00"}, "_b": {"min_value": "2022/03/04"},
                            "_c": {"min_value": "garbage-suite"}, "_d": {"min_value": "  "}})
        assert SMD.field_min_date("_a") == date(2022, 1, 1)
        assert SMD.field_min_date("_b") == date(2022, 3, 4)
        with S.capture_logs() as records:
            assert SMD.field_min_date("_c", "D") == "D" and SMD.field_min_date("_c", "D") == "D"
        assert len([r for r in records if "not a date" in r.getMessage()]) == 1
        assert SMD.field_min_date("_d", "D") == "D"
        for label in ("Effective date of Data", "Calculation Date", "Commencement Date"):
            assert isinstance(SMD.field_min_date(label), date), label
    finally:
        SMD._FIELDS.clear()
        SMD._FIELDS.update(saved)


def test_class_registry_logs_a_failing_product():
    import dataio.state_persistence as SP
    import products
    baseline = SP._build_class_registry()

    class Broken:
        code = "SUITE-BROKEN"

        def new(self):
            raise RuntimeError("suite-broken-product")

    original = products.PRODUCTS
    products.PRODUCTS = list(original) + [Broken()]
    try:
        with S.capture_logs() as records:
            registry = SP._build_class_registry()
    finally:
        products.PRODUCTS = original
    assert registry.keys() == baseline.keys()
    assert any("SUITE-BROKEN" in r.getMessage() and r.exc_info for r in records)


def test_damaged_save_container_keeps_original_error():
    import dataio.state_persistence as SP
    data = SP.save_state_bytes(_state())
    if not zipfile.is_zipfile(io.BytesIO(data)):
        raise S.Skip("save format is not a zip container")
    src = zipfile.ZipFile(io.BytesIO(data))
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w") as dst:
        for info in src.infolist():
            dst.writestr(info, b"{not json" if info.filename == SP._STATE_ENTRY else src.read(info))
    try:
        SP.load_state_any(buf.getvalue())
        raise AssertionError("damaged container loaded")
    except ValueError as exc:
        assert exc.__cause__ is not None, f"cause chain lost: {exc}"


if __name__ == "__main__":
    from tests.run_tests import main
    sys.exit(main(["--file", __file__]))
