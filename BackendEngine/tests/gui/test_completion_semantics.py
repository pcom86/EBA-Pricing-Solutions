from __future__ import annotations

import threading
from pathlib import Path
from types import SimpleNamespace

import polars as pl
import pytest
from gap_pricing_gui import quote_runner
from gap_pricing_gui.main_window import GapWindow
from PySide6 import QtCore, QtWidgets


@pytest.fixture(scope="module")
def app():
    import os
    os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
    return QtWidgets.QApplication.instance() or QtWidgets.QApplication([])


@pytest.fixture
def window(app, monkeypatch, tmp_path):
    settings = SimpleNamespace(
        db_enabled=True, staging_dir=tmp_path / "staging",
        artifact_root=str(tmp_path / "artifacts"), db_connection_string="fake",
        input_dir=str(tmp_path), output_dir=str(tmp_path / "output"),
        pricing_workers=1,
    )
    monkeypatch.setattr("gap_pricing_gui.main_window.validate_gui_settings", lambda: settings)
    monkeypatch.setattr("gap_pricing_gui.workers.StartupThread.start", lambda self: None)
    monkeypatch.setattr(quote_runner, "get_settings", lambda: settings)
    monkeypatch.setattr(quote_runner, "snapshot_folders", lambda: ("basis", "assumptions"))
    monkeypatch.setattr(quote_runner, "output_directory", lambda value: Path(settings.output_dir))

    def write_report(*, workbook_path, **kwargs):
        workbook_path.write_bytes(b"report")
        pl.DataFrame({"value": [1]}).write_parquet(
            workbook_path.with_name(workbook_path.stem + "_calc.parquet"))

    monkeypatch.setattr("reporting.write_pricing_report", write_report)
    result = quote_runner.QuoteResult(
        ctr_path="test.ctr", scheme_name="Test", quote_number="1", calculation_date="",
        active_products=(), per_product_results={}, aggregates={}, ctr_bundle=object(),
    )
    w = GapWindow()
    w.result = result
    yield w, settings
    w._warm_timer.stop()
    w.close()
    app.processEvents()


@pytest.mark.parametrize("outcome", ["success", "failure", "exception"])
def test_gui_report_and_database_outcomes_are_separate(window, app, monkeypatch, outcome):
    w, _ = window
    started, release, finished = threading.Event(), threading.Event(), threading.Event()
    messages = []

    def load(*args, **kwargs):
        started.set()
        try:
            assert release.wait(5)
            if outcome == "exception":
                raise RuntimeError("sensitive details")
            return ({"status": "success", "run_id": "test"} if outcome == "success"
                    else {"status": "failure", "error": "sensitive details"})
        finally:
            finished.set()

    monkeypatch.setattr("pricing_engine.db_loader.load_run_to_db", load)
    monkeypatch.setattr(QtWidgets.QMessageBox, "information",
                        lambda *args: messages.append(("info", args[1], args[2])))
    monkeypatch.setattr(QtWidgets.QMessageBox, "critical",
                        lambda *args: messages.append(("error", args[1], args[2])))
    w.show()
    try:
        w.on_save()
        assert started.wait(5)
        assert any("Report written" in text for _, _, text in messages)
        assert "pending" in w._persistence_status.text().lower()
        w._close_grace_elapsed_ms = w._CLOSE_GRACE_MAX_WAIT_MS
        w.close()
        assert w.isVisible(), "a pending database worker must keep the window alive"
        release.set()
        assert finished.wait(5)
        loop = QtCore.QEventLoop()
        w._persistence_changed.connect(loop.quit)
        QtCore.QTimer.singleShot(5000, loop.quit)
        loop.exec()
        app.processEvents()
        expected = "complete" if outcome == "success" else "failed"
        assert expected in w._persistence_status.text().lower()
        assert not w.isVisible(), "the deferred close should finish after the database outcome"
        assert all("sensitive details" not in text for _, _, text in messages)
        if outcome != "success":
            assert any(kind == "error" and "database" in title.lower()
                       for kind, title, _ in messages)
    finally:
        release.set()
        finished.wait(5)
        app.processEvents()


def test_gui_report_with_database_disabled_has_no_persistence_outcome(window, monkeypatch):
    w, settings = window
    settings.db_enabled = False
    messages = []
    monkeypatch.setattr(QtWidgets.QMessageBox, "information",
                        lambda *args: messages.append(args[2]))
    monkeypatch.setattr(QtWidgets.QMessageBox, "critical",
                        lambda *args: pytest.fail(f"unexpected error: {args[1]}"))
    w.on_save()
    assert any("Report written" in message for message in messages)
    assert not w._persistence_status.text()


def test_gui_thread_start_failure_does_not_retract_report(window, monkeypatch):
    w, _ = window
    messages = []
    monkeypatch.setattr("threading.Thread.start",
                        lambda self: (_ for _ in ()).throw(RuntimeError("start failed")))
    monkeypatch.setattr(QtWidgets.QMessageBox, "information",
                        lambda *args: messages.append(("info", args[2])))
    monkeypatch.setattr(QtWidgets.QMessageBox, "critical",
                        lambda *args: messages.append(("error", args[2])))
    w.on_save()
    assert any(kind == "info" and "Report written" in text for kind, text in messages)
    assert any(kind == "error" and "database persistence failed" in text.lower()
               for kind, text in messages)
    assert "failed" in w._persistence_status.text().lower()
    assert not w._pending_persistence


def test_callback_failure_does_not_leak_a_pending_worker(window):
    from gap_pricing_gui import warm_state

    w, settings = window
    states = []

    def callback(state):
        states.append(state)
        if state == "pending":
            raise RuntimeError("callback failed")

    path = quote_runner.save_report(w.result, persistence_callback=callback)
    assert path.is_file()
    assert states == ["pending", "failed"]
    assert not getattr(w.result, "_db_load_started", False)
    assert warm_state.db_writes_pending() == 0
    assert not any(settings.staging_dir.iterdir())


def test_gui_keeps_other_database_work_visible(window, monkeypatch):
    w, _ = window
    first = w.result
    second = SimpleNamespace(scheme_name="Second", quote_number="2")
    monkeypatch.setattr(QtWidgets.QMessageBox, "critical", lambda *args: None)
    w._persistence_changed.emit(first, "pending")
    w._persistence_changed.emit(second, "pending")
    w._persistence_changed.emit(first, "complete")
    assert "1 pending" in w._persistence_status.text().lower()
    w._persistence_changed.emit(second, "complete")
    assert not w._pending_persistence


def test_gui_report_failure_does_not_start_database(window, monkeypatch):
    w, _ = window
    monkeypatch.setattr("reporting.write_pricing_report",
                        lambda **kwargs: (_ for _ in ()).throw(OSError("report failure")))
    messages = []
    monkeypatch.setattr(QtWidgets.QMessageBox, "critical",
                        lambda *args: messages.append(args[1]))
    w.on_save()
    assert messages == ["Save failed"]
    assert not w._pending_persistence
    assert not getattr(w.result, "_db_load_started", False)


def test_gui_batch_waits_for_reports_and_database(monkeypatch, app):
    from gap_pricing_gui.workers import BatchThread

    seen = []
    monkeypatch.setattr("pricing_engine.concurrent_runner.run_quotes_concurrent",
                        lambda *args, **kwargs: seen.append(kwargs) or pl.DataFrame())
    worker = BatchThread([], object(), object(), "output", 1, write_report=True)
    worker.run()
    assert seen[0]["wait_for_reports"] is True
    assert seen[0]["write_report"] is True
