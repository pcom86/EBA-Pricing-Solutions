"""Qt-level behaviour (offscreen): GUI-thread error reporting, Qt message routing, protected
save folders, Save/Open Progress, tender-JSON import encoding, census CSV import (blank
padding, encodings, confirmation), crash recovery archiving, and autosave failure handling
in MainWindow. Message boxes and file dialogs are replaced by scripted fakes."""
import os
import sys
import _support as S

import logging
import threading
import time
import types
from datetime import date
from pathlib import Path

_PATCHED = {}


def _boom(*_args, **_kwargs):
    raise TypeError("test-boom")


class FakeMB:
    """Scripted QMessageBox: records calls; question() returns `answer`."""
    calls = []
    answer = None

    @classmethod
    def reset(cls, answer=None):
        cls.calls, cls.answer = [], answer

    @classmethod
    def kinds(cls):
        return [k for k, _ in cls.calls]


class FakeFD:
    save_path = open_path = dir_path = ""
    getSaveFileName = staticmethod(lambda *a, **k: (FakeFD.save_path, ""))
    getOpenFileName = staticmethod(lambda *a, **k: (FakeFD.open_path, ""))
    getExistingDirectory = staticmethod(lambda *a, **k: FakeFD.dir_path)


def _env():
    """QApplication + app modules with scripted dialogs (patched once per process)."""
    app = S.qt_app()
    if not _PATCHED:
        from PySide6.QtWidgets import QMessageBox
        for kind in ("information", "warning", "critical", "question"):
            def method(*args, _kind=kind, **_kwargs):
                FakeMB.calls.append((_kind, " | ".join(str(a) for a in args[1:3])))
                return FakeMB.answer if _kind == "question" else QMessageBox.StandardButton.Ok
            setattr(FakeMB, kind, staticmethod(method))
        for name in ("Yes", "No", "Cancel", "Ok", "Close", "StandardButton", "Icon"):
            setattr(FakeMB, name, getattr(QMessageBox, name))
        import ui.file_dialogs as FDM
        import ui.main_window as MWM
        import ui.members_page as MPM
        from dataio import autosave as A
        for module in (MWM, MPM, FDM):
            module.QMessageBox = FakeMB
        for module in (MWM, MPM):
            module.QFileDialog = FakeFD
        A.LAN_AUDIT_DIR = None
        _PATCHED.update(app=app, QMessageBox=QMessageBox, MWM=MWM, MPM=MPM, FDM=FDM, A=A)
    return types.SimpleNamespace(**_PATCHED)


def _state():
    from core.app_state import SchemeState
    return SchemeState()


def _main_window_stub(env, state):
    """MainWindow methods bound to a light object (no real window, no timers)."""
    MW = env.MWM.MainWindow
    stub = types.SimpleNamespace(state=state, adopted=[], messages=[], applied=[])
    stub._slug = MW._slug
    stub._describe_save_error = MW._describe_save_error
    for name in ("_export_ctr_atomic", "_save_ctr", "_save_progress", "_open_progress", "_import_json",
                 "_offer_crash_recovery_if_any", "_write_autosave_now", "_persist_on_close"):
        setattr(stub, name, types.MethodType(getattr(MW, name), stub))
    stub._adopt_loaded_state = stub.adopted.append
    for name in ("_rebind_quote", "_rebuild_quote_tabs", "_rebuild_nav", "validate"):
        setattr(stub, name, lambda: None)
    stub.statusBar = lambda: types.SimpleNamespace(
        showMessage=lambda text, timeout=0: stub.messages.append(text))
    stub._apply_json = stub.applied.append
    return stub


# ── error reporting ──────────────────────────────────────────────────────────

def test_worker_thread_error_is_shown_once_on_the_gui_thread():
    env = _env()
    from core import logging_setup as L
    from ui.error_reporting import ErrorReporter
    L.install_exception_hooks()
    shown = []
    reporter = ErrorReporter(S.HOME / "crash.log", presenter=lambda s, d: shown.append(
        (s, threading.current_thread() is threading.main_thread())))
    L.set_error_notifier(reporter.notify)

    def fail():
        raise RuntimeError("suite-qt")
    try:
        for _ in range(2):
            worker = threading.Thread(target=fail, name="suite-qt-worker")
            worker.start()
            worker.join()
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline and reporter.shown_count + reporter.suppressed_count < 2:
            env.app.processEvents()
            time.sleep(0.02)
    finally:
        L.set_error_notifier(None)
    assert len(shown) == 1 and shown[0][1] is True, shown
    assert reporter.suppressed_count == 1


def test_qt_warnings_are_routed_to_the_qt_logger():
    _env()
    from PySide6 import QtCore
    if not hasattr(QtCore, "qWarning"):
        raise S.Skip("QtCore.qWarning not exposed by this PySide6 build")
    from ui.error_reporting import install_qt_message_handler
    install_qt_message_handler()
    with S.capture_logs() as records:
        QtCore.qWarning("suite-qwarning")
    assert any(r.name == "qt" and "suite-qwarning" in r.getMessage() for r in records)


def test_member_choice_delegates_project_authoritative_data():
    env = _env()
    from rules import category_master_data as master
    page = env.MPM.MembersPage(_state())
    try:
        assert page._gender_delegate._choices == master.options("MEMBER_GENDER")
        assert page._status_delegate._choices == master.options("MEMBER_STATUS")
        assert page._flag_delegate._choices == ["", *master.options("MEMBER_JUDGEMENT")]
    finally:
        page.close()


# ── file dialogs / save & open ───────────────────────────────────────────────

def test_app_folders_are_protected_and_documents_is_not():
    env = _env()
    from core.settings import get_settings
    FDM = env.FDM
    assert FDM.is_protected(S.PYTHON_APP_ROOT) and FDM.is_protected(S.PYTHON_APP_ROOT / "dataio")
    assert FDM.is_protected(get_settings().app_home / "cache")
    docs = S.user_dir()
    assert not FDM.is_protected(docs)
    FDM.remember(S.PYTHON_APP_ROOT)
    assert FDM.start_dir() != S.PYTHON_APP_ROOT, "a protected folder was remembered"


def test_save_progress_refuses_app_folder_and_round_trips_from_documents():
    env = _env()
    stub = _main_window_stub(env, _state())
    docs = S.user_dir()
    FakeMB.reset()
    FakeFD.save_path = str(S.PYTHON_APP_ROOT / "suite_should_not_exist.ttsave")
    stub._save_progress()
    assert not (S.PYTHON_APP_ROOT / "suite_should_not_exist.ttsave").exists() and FakeMB.kinds() == ["warning"], FakeMB.calls
    FakeMB.reset()
    FakeFD.save_path = str(docs / "scheme_progress")
    stub._save_progress()
    saved = docs / "scheme_progress.ttsave"
    assert saved.exists() and FakeMB.kinds() == ["information"], FakeMB.calls
    assert not list(docs.glob(".autosave_tmp_*"))
    FakeMB.reset()
    FakeFD.open_path = str(saved)
    stub._open_progress()
    assert len(stub.adopted) == 1 and type(stub.adopted[0]).__name__ == "SchemeState", FakeMB.calls
    corrupt = docs / "corrupt.ttsave"
    corrupt.write_bytes(b"not a save")
    FakeMB.reset()
    FakeFD.open_path = str(corrupt)
    stub._open_progress()
    assert FakeMB.kinds() == ["critical"] and len(stub.adopted) == 1


def test_open_oversized_save_preserves_current_state_before_reading():
    from pathlib import Path
    from unittest.mock import patch
    env = _env()
    state = _state()
    stub = _main_window_stub(env, state)
    path = S.user_dir() / "oversized.ttsave"
    with path.open("wb") as stream:
        stream.truncate(10 * 1024 * 1024 + 1)
    real_open = Path.open

    def guarded_open(candidate, *args, **kwargs):
        if candidate == path:
            raise AssertionError("oversized file was opened")
        return real_open(candidate, *args, **kwargs)

    FakeFD.open_path = str(path)
    FakeMB.reset()
    with patch.object(Path, "open", guarded_open):
        stub._open_progress()
    assert FakeMB.kinds() == ["critical"] and not stub.adopted
    assert "too large" in FakeMB.calls[-1][1].lower(), FakeMB.calls
    assert stub.state is state and path.stat().st_size == 10 * 1024 * 1024 + 1


def _export_quotes(names, existing=None, race=False):
    env = _env()
    state = _state()
    quotes = [state.active_quote()]
    for _ in names[1:]:
        quotes.append(state.add_quote())
    for index, (quote, name) in enumerate(zip(quotes, names), 1):
        quote.name = name
        quote.scheme.broker = f"quote-{index}"
    state.scheme.scheme_name = "Synthetic"
    folder = S.user_dir()
    for filename, contents in (existing or {}).items():
        (folder / filename).write_bytes(contents)
    original = env.MWM.export_ctr
    raced = False

    def export_marker(_state, quote, path):
        nonlocal raced
        Path(path).write_bytes(quote.scheme.broker.encode())
        if race and not raced:
            (folder / "Synthetic_Race.ctr").write_bytes(b"other-writer")
            raced = True

    env.MWM.export_ctr = export_marker
    FakeFD.dir_path = str(folder)
    FakeMB.reset(env.QMessageBox.Yes)
    try:
        _main_window_stub(env, state)._save_ctr()
    finally:
        env.MWM.export_ctr = original
    assert FakeMB.kinds() == ["question", "information"], FakeMB.calls
    assert not list(folder.glob("*.partial.ctr"))
    return {p.name: p.read_bytes() for p in folder.glob("*.ctr")}


def test_ctr_export_duplicate_quote_names_do_not_overwrite():
    actual = _export_quotes(["Same", "Same"])
    assert actual == {
        "Synthetic_Same.ctr": b"quote-1",
        "Synthetic_Same_2.ctr": b"quote-2",
    }, actual


def test_ctr_export_sanitized_collisions_and_multiple_quotes():
    actual = _export_quotes(["A B", "A-B", "A B", "A_2", "Other"])
    assert actual == {
        "Synthetic_A_B.ctr": b"quote-1",
        "Synthetic_A_B_2.ctr": b"quote-2",
        "Synthetic_A_B_3.ctr": b"quote-3",
        "Synthetic_A_2.ctr": b"quote-4",
        "Synthetic_Other.ctr": b"quote-5",
    }, actual


def test_ctr_export_preserves_preexisting_file():
    actual = _export_quotes(["Same", "Same"], {"Synthetic_Same.ctr": b"unrelated"})
    assert actual == {
        "Synthetic_Same.ctr": b"unrelated",
        "Synthetic_Same_2.ctr": b"quote-1",
        "Synthetic_Same_3.ctr": b"quote-2",
    }, actual


def test_ctr_export_preserves_file_created_during_export():
    actual = _export_quotes(["Race", "Other"], race=True)
    assert actual == {
        "Synthetic_Race.ctr": b"other-writer",
        "Synthetic_Race_2.ctr": b"quote-1",
        "Synthetic_Other.ctr": b"quote-2",
    }, actual


def test_ctr_single_export_preserves_preexisting_file():
    env = _env()
    state = _state()
    state.active_quote().scheme.broker = "quote-1"
    folder = S.user_dir()
    target = folder / "chosen.ctr"
    target.write_bytes(b"unrelated")
    FakeFD.save_path = str(target)
    FakeMB.reset()
    original = env.MWM.export_ctr
    env.MWM.export_ctr = lambda _state, quote, path: Path(path).write_bytes(
        quote.scheme.broker.encode())
    try:
        _main_window_stub(env, state)._save_ctr()
    finally:
        env.MWM.export_ctr = original
    assert FakeMB.kinds() == ["information"], FakeMB.calls
    assert target.read_bytes() == b"unrelated"
    assert (folder / "chosen_2.ctr").read_bytes() == b"quote-1"


def test_ctr_publication_failure_is_reported_without_partial_file():
    env = _env()
    state = _state()
    folder = S.user_dir()
    target = folder / "chosen.ctr"
    target.write_bytes(b"unrelated")
    FakeFD.save_path = str(target)
    FakeMB.reset()
    original_export, original_link, original_rename = env.MWM.export_ctr, env.MWM.os.link, env.MWM.os.rename
    env.MWM.export_ctr = lambda _state, _quote, path: Path(path).write_bytes(b"quote")

    def fail_link(*_args):
        raise OSError("publication unavailable")

    env.MWM.os.link = env.MWM.os.rename = fail_link
    try:
        _main_window_stub(env, state)._save_ctr()
    finally:
        env.MWM.export_ctr, env.MWM.os.link, env.MWM.os.rename = (
            original_export, original_link, original_rename)
    assert FakeMB.kinds() == ["critical"], FakeMB.calls
    assert target.read_bytes() == b"unrelated"
    assert not list(folder.glob("*.partial.ctr"))


def test_ctr_batch_publishes_valid_quote_specific_workbooks():
    env = _env()
    from dataio.ctr_catinput_layout import SD_ROW2
    from openpyxl.utils import get_column_letter

    state = _state()
    first = state.active_quote()
    second = state.add_quote()
    for quote, broker in ((first, "Synthetic One"), (second, "Synthetic Two")):
        quote.name = "Same"
        quote.scheme.broker = broker
    state.scheme.scheme_name = "Synthetic"
    folder = S.user_dir()
    FakeFD.dir_path = str(folder)
    FakeMB.reset(env.QMessageBox.Yes)
    _main_window_stub(env, state)._save_ctr()
    assert FakeMB.kinds() == ["question", "information"], FakeMB.calls
    broker_col = next(col for col, header in SD_ROW2.items() if header == "Broker Name")
    cell = f"{get_column_letter(broker_col)}3"
    for filename, broker in (("Synthetic_Same.ctr", "Synthetic One"),
                             ("Synthetic_Same_2.ctr", "Synthetic Two")):
        cells = S.workbook_cells(folder / filename)
        assert cells["Scheme Details - Save"][cell] == broker


def _assert_ctr_export_without_hard_links(error_type):
    env = _env()
    if env.MWM.os.name != "nt":
        raise S.Skip("Windows atomic no-replace rename is required for this fallback")
    original = env.MWM.os.link
    calls = []

    def unavailable(*_args):
        calls.append(True)
        raise error_type("hard links unavailable")

    env.MWM.os.link = unavailable
    try:
        actual = _export_quotes(["Same", "Same"], {"Synthetic_Same.ctr": b"unrelated"})
    finally:
        env.MWM.os.link = original
    assert calls
    assert actual == {
        "Synthetic_Same.ctr": b"unrelated",
        "Synthetic_Same_2.ctr": b"quote-1",
        "Synthetic_Same_3.ctr": b"quote-2",
    }, actual


def test_ctr_export_when_hard_links_raise_not_implemented():
    _assert_ctr_export_without_hard_links(NotImplementedError)


def test_ctr_export_when_hard_links_raise_os_error():
    _assert_ctr_export_without_hard_links(OSError)


def test_ctr_fallback_publishes_valid_quote_specific_workbooks():
    env = _env()
    if env.MWM.os.name != "nt":
        raise S.Skip("Windows atomic no-replace rename is required for this fallback")
    original = env.MWM.os.link

    def unavailable(*_args):
        raise OSError("hard links unavailable")

    env.MWM.os.link = unavailable
    try:
        test_ctr_batch_publishes_valid_quote_specific_workbooks()
    finally:
        env.MWM.os.link = original


def test_ctr_concurrent_exports_use_separate_partial_files():
    env = _env()
    state = _state()
    quotes = [state.active_quote(), state.add_quote()]
    for index, quote in enumerate(quotes, 1):
        quote.scheme.broker = f"quote-{index}"
    folder = S.user_dir()
    target = folder / "chosen.ctr"
    barrier = threading.Barrier(2)
    original = env.MWM.export_ctr
    errors = []

    def export_marker(_state, quote, path):
        Path(path).write_bytes(quote.scheme.broker.encode())
        barrier.wait(timeout=10)

    def publish(quote):
        try:
            _main_window_stub(env, state)._export_ctr_atomic(quote, target)
        except Exception as exc:
            errors.append(exc)

    env.MWM.export_ctr = export_marker
    try:
        workers = [threading.Thread(target=publish, args=(quote,)) for quote in quotes]
        for worker in workers:
            worker.start()
        for worker in workers:
            worker.join(timeout=15)
        assert all(not worker.is_alive() for worker in workers)
    finally:
        env.MWM.export_ctr = original
    assert not errors, errors
    assert {p.name for p in folder.iterdir()} == {"chosen.ctr", "chosen_2.ctr"}
    assert {p.read_bytes() for p in folder.iterdir()} == {b"quote-1", b"quote-2"}


def test_ctr_fallback_preserves_competing_writer_and_cleans_up():
    env = _env()
    if env.MWM.os.name != "nt":
        raise S.Skip("Windows atomic no-replace rename is required for this fallback")
    state = _state()
    state.active_quote().scheme.broker = "quote-1"
    folder = S.user_dir()
    target = folder / "chosen.ctr"
    FakeFD.save_path = str(target)
    FakeMB.reset()
    original_export, original_link, original_rename = env.MWM.export_ctr, env.MWM.os.link, env.MWM.os.rename
    raced = False
    env.MWM.export_ctr = lambda _state, quote, path: Path(path).write_bytes(
        quote.scheme.broker.encode())

    def unavailable(*_args):
        raise OSError("hard links unavailable")

    def race_on_rename(source, destination):
        nonlocal raced
        if not raced:
            Path(destination).write_bytes(b"other-writer")
            raced = True
        return original_rename(source, destination)

    env.MWM.os.link, env.MWM.os.rename = unavailable, race_on_rename
    try:
        _main_window_stub(env, state)._save_ctr()
    finally:
        env.MWM.export_ctr, env.MWM.os.link, env.MWM.os.rename = (
            original_export, original_link, original_rename)
    assert FakeMB.kinds() == ["information"], FakeMB.calls
    assert target.read_bytes() == b"other-writer"
    assert (folder / "chosen_2.ctr").read_bytes() == b"quote-1"
    assert sorted(p.name for p in folder.iterdir()) == ["chosen.ctr", "chosen_2.ctr"]


def test_ctr_fallback_publication_failure_leaves_no_final_or_partial():
    env = _env()
    if env.MWM.os.name != "nt":
        raise S.Skip("Windows atomic no-replace rename is required for this fallback")
    state = _state()
    folder = S.user_dir()
    target = folder / "chosen.ctr"
    FakeFD.save_path = str(target)
    FakeMB.reset()
    original_export, original_link, original_rename = env.MWM.export_ctr, env.MWM.os.link, env.MWM.os.rename
    env.MWM.export_ctr = lambda _state, _quote, path: Path(path).write_bytes(b"complete")
    calls = []

    def unavailable(*_args):
        raise OSError("publication unavailable")

    def fail_publish(source, destination):
        calls.append(True)
        assert Path(source).read_bytes() == b"complete"
        assert not Path(destination).exists()
        raise OSError("rename failed")

    env.MWM.os.link, env.MWM.os.rename = unavailable, fail_publish
    try:
        _main_window_stub(env, state)._save_ctr()
    finally:
        env.MWM.export_ctr, env.MWM.os.link, env.MWM.os.rename = (
            original_export, original_link, original_rename)
    assert calls
    assert FakeMB.kinds() == ["critical"], FakeMB.calls
    assert not list(folder.iterdir())


def test_ctr_exporter_failure_cleans_up_partial():
    env = _env()
    state = _state()
    folder = S.user_dir()
    target = folder / "chosen.ctr"
    FakeFD.save_path = str(target)
    FakeMB.reset()
    original = env.MWM.export_ctr

    def fail_export(_state, _quote, path):
        Path(path).write_bytes(b"partial")
        raise OSError("export failed")

    env.MWM.export_ctr = fail_export
    try:
        _main_window_stub(env, state)._save_ctr()
    finally:
        env.MWM.export_ctr = original
    assert FakeMB.kinds() == ["critical"], FakeMB.calls
    assert not list(folder.iterdir())


def test_ctr_export_does_not_replace_preexisting_partial():
    env = _env()
    state = _state()
    state.active_quote().scheme.broker = "quote-1"
    folder = S.user_dir()
    target = folder / "chosen.ctr"
    partial = folder / f".chosen.{os.getpid()}.partial.ctr"
    partial.write_bytes(b"unrelated")
    FakeFD.save_path = str(target)
    FakeMB.reset()
    original = env.MWM.export_ctr
    env.MWM.export_ctr = lambda _state, quote, path: Path(path).write_bytes(
        quote.scheme.broker.encode())
    try:
        _main_window_stub(env, state)._save_ctr()
    finally:
        env.MWM.export_ctr = original
    assert FakeMB.kinds() == ["information"], FakeMB.calls
    assert partial.read_bytes() == b"unrelated"
    assert target.read_bytes() == b"quote-1"
    assert sorted(p.name for p in folder.iterdir()) == sorted([partial.name, target.name])


def test_scheme_date_rebinding_preserves_each_quote_and_emits_no_change():
    _env()
    from core.models import SchemeInputs
    from ui.scheme_page import SchemePage, _MIN_DATE

    page = SchemePage()
    changes = []
    page.changed.connect(lambda: changes.append(True))
    a = SchemeInputs(calc_date=date(2025, 1, 2), commencement=date(2025, 2, 3),
                     effective_date_of_data=date(2025, 3, 4))
    b = SchemeInputs(calc_date=date(2026, 4, 5), commencement=date(2026, 5, 6),
                     effective_date_of_data=date(2026, 6, 7))
    empty = SchemeInputs(calc_date=None, commencement=None, effective_date_of_data=None)
    mixed = SchemeInputs(calc_date=date(2026, 1, 1), commencement=date(2026, 2, 1),
                         effective_date_of_data=None)
    missing_calc = SchemeInputs(calc_date=None, commencement=date(2026, 2, 1),
                                effective_date_of_data=date(2026, 3, 1))
    missing_commencement = SchemeInputs(calc_date=date(2026, 1, 1), commencement=None,
                                        effective_date_of_data=date(2026, 3, 1))
    boundary = SchemeInputs(calc_date=_MIN_DATE, commencement=_MIN_DATE,
                            effective_date_of_data=_MIN_DATE)

    def dates(scheme):
        return (scheme.calc_date, scheme.commencement, scheme.effective_date_of_data)

    try:
        for scheme in (a, empty, empty, b, a, b, mixed, missing_calc,
                       missing_commencement, boundary, b):
            page.load(scheme)
            assert dates(page.collect()) == dates(scheme), (dates(scheme), dates(page.collect()))
            assert not changes, "programmatic load emitted changed"
        page.load(empty)
        from PySide6.QtCore import QDate
        page.calc_date.setDate(QDate(2026, 8, 1))
        assert changes == [True], "user date change did not emit changed"
        assert dates(page.collect()) == (date(2026, 8, 1), None, None)
    finally:
        page.close()


def test_tender_json_import_accepts_bom_and_rejects_non_utf8():
    env = _env()
    stub = _main_window_stub(env, _state())
    p = S.user_dir() / "bom.json"
    p.write_bytes(b"\xef\xbb\xbf" + b'{"client": {"name": "X"}}')
    FakeMB.reset()
    FakeFD.open_path = str(p)
    stub._import_json()
    assert stub.applied == ['{"client": {"name": "X"}}'], stub.applied
    p.write_bytes('{"client": {"name": "Zo\xeb"}}'.encode("cp1252"))
    stub._import_json()
    assert len(stub.applied) == 1 and FakeMB.kinds() == ["critical"], FakeMB.calls


# ── members page ─────────────────────────────────────────────────────────────

def test_census_csv_import_ignores_padding_and_confirms_replacement():
    env = _env()
    state = _state()
    page = env.MPM.MembersPage(state)
    quote = state.active_quote()
    sheet = page.sheet
    page._show_sheet(sheet)                       # pads the sheet with blank rows, as the UI does

    def real():
        return sum(1 for r in ((quote.members or {}).get(sheet) or []) if not r.is_blank())
    assert real() == 0 and len(quote.members[sheet]) > 0, "expected blank padding only"
    try:
        col = page.model.col_of("name")
    except StopIteration:
        col = page.model.col_of("member_id")

    def csv_rows(values):
        return "\r\n".join(["Member name"] + ["," * col + v for v in values]) + "\r\n"
    p = S.user_dir() / "census.csv"
    p.write_bytes(csv_rows([]).encode("cp1252"))
    FakeMB.reset(env.QMessageBox.Yes)
    FakeFD.open_path = str(p)
    page._import_csv()
    assert real() == 0 and FakeMB.kinds() == ["warning"], FakeMB.calls

    p.write_bytes((csv_rows(["Zo\xeb", "Ann"]) + "\r\n" + csv_rows(["Bob"]).split("\r\n", 1)[1]).encode("cp1252"))
    FakeMB.reset(env.QMessageBox.Yes)
    page._import_csv()
    assert FakeMB.kinds() == ["information"], f"prompted on a padding-only sheet: {FakeMB.calls}"
    assert "Loaded 3 rows" in FakeMB.calls[-1][1], FakeMB.calls
    assert real() == 3
    assert any("Zo\xeb" in str(v) for r in quote.members[sheet] for v in vars(r).values()), "cp1252 text mangled"

    p.write_bytes(csv_rows(["A", "B", "C", "D"]).encode("cp1252"))
    FakeMB.reset(env.QMessageBox.No)
    page._import_csv()
    assert real() == 3 and FakeMB.kinds() == ["question"], FakeMB.calls
    assert "3 row(s) with data" in FakeMB.calls[0][1], FakeMB.calls

    FakeMB.reset(env.QMessageBox.Yes)
    FakeFD.open_path = str(S.HOME / "missing.csv")
    page._import_csv()
    assert real() == 3 and FakeMB.kinds() == ["critical"], FakeMB.calls


# ── autosave in MainWindow ───────────────────────────────────────────────────

def test_crash_recovery_archives_leftovers_and_reautosaves():
    env = _env()
    A = env.A
    from dataio.state_persistence import save_state_bytes
    data = save_state_bytes(_state())
    folder = A._local_autosave_dir()
    leftovers = [folder / "autosave_suitedead0001.ttsave", folder / "autosave_suitedead0002.ttsave"]
    for i, path in enumerate(leftovers):
        path.write_bytes(data)
        os.utime(path, (time.time() - 100 + i * 10,) * 2)
    stub = _main_window_stub(env, _state())
    FakeMB.reset(env.QMessageBox.Yes)
    stub._offer_crash_recovery_if_any()
    assert len(stub.adopted) == 1, FakeMB.calls
    assert not any(p.exists() for p in leftovers), "leftovers still in the autosave folder"
    assert len(list(A.archive_dir().glob("autosave_suitedead000*"))) == 2
    assert A.current_session_path().exists(), "recovered state not autosaved"
    A.clear_autosave()


def test_failed_crash_recovery_keeps_original_and_current_state():
    from unittest.mock import patch
    env = _env()
    A = env.A
    folder = S.scratch_dir()
    latest = folder / "autosave_invalid.ttsave"
    older = folder / "autosave_older.ttsave"
    latest.write_bytes(b"PK\x03\x04invalid")
    older.write_bytes(b"older")
    state = _state()
    stub = _main_window_stub(env, state)
    FakeMB.reset(env.QMessageBox.Yes)
    with patch.object(A, "list_recoverable_autosaves", return_value=[latest, older]):
        stub._offer_crash_recovery_if_any()
    assert FakeMB.kinds() == ["question", "critical"], FakeMB.calls
    assert not stub.adopted and stub.state is state
    assert latest.read_bytes() == b"PK\x03\x04invalid" and older.read_bytes() == b"older"


def test_autosave_failure_is_surfaced_then_cleared():
    env = _env()
    A = env.A
    stub = _main_window_stub(env, _state())
    stub._write_autosave_now()
    assert not stub.messages, stub.messages
    original, A.save_state_bytes = A.save_state_bytes, _boom
    try:
        stub._write_autosave_now()
    finally:
        A.save_state_bytes = original
    assert "FAILED" in stub.messages[-1] and stub._autosave_failures == 1, stub.messages
    stub._write_autosave_now()
    assert stub.messages[-1] == "Autosave restored." and stub._autosave_failures == 0
    A.clear_autosave()


def test_close_keeps_the_recovery_file_when_the_final_save_fails():
    env = _env()
    A = env.A
    stub = _main_window_stub(env, _state())
    path = A.current_session_path()
    assert stub._persist_on_close() is True and not path.exists()
    A.write_autosave(stub.state)
    before = path.read_bytes()
    original, A.save_state_bytes = A.save_state_bytes, _boom
    try:
        assert stub._persist_on_close() is False
    finally:
        A.save_state_bytes = original
    assert path.exists() and path.read_bytes() == before
    A.clear_autosave()


if __name__ == "__main__":
    from tests.run_tests import main
    sys.exit(main(["--file", __file__]))
