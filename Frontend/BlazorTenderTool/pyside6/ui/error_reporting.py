"""
ui/error_reporting.py
---------------------
Qt bridge for core/logging_setup.py.

* ErrorReporter turns uncaught exceptions from ANY thread into a dialog on the GUI thread
  (queued signal), with re-entrancy protection, de-duplication of repeated errors and a
  per-session dialog cap, so a fault inside a paint handler cannot spawn a dialog storm.
* install_qt_message_handler() routes Qt's own qDebug/qWarning/qCritical/qFatal output into
  the "qt" logger instead of an invisible console.
"""
from __future__ import annotations

import logging
import time
import traceback
from pathlib import Path
from types import TracebackType
from typing import Callable, Dict, Optional, Type

from PySide6.QtCore import QObject, Qt, QtMsgType, Signal, Slot, qInstallMessageHandler
from PySide6.QtWidgets import QApplication, QMessageBox

from core import logging_setup

_log = logging.getLogger(__name__)
_qt_log = logging.getLogger("qt")

Presenter = Callable[[str, str], None]

_SUMMARY_MAX_CHARS = 600
DEFAULT_DEDUPE_SECONDS = 10.0
DEFAULT_MAX_DIALOGS = 5


class ErrorReporter(QObject):
    """Thread-safe uncaught-exception notifier. Lives on (and presents on) the GUI thread."""

    _report = Signal(str, str, str)  # dedupe key, summary, full traceback

    def __init__(self, crash_log: Path, presenter: Optional[Presenter] = None,
                 parent: Optional[QObject] = None, *, dedupe_seconds: float = DEFAULT_DEDUPE_SECONDS,
                 max_dialogs: int = DEFAULT_MAX_DIALOGS) -> None:
        super().__init__(parent)
        self._crash_log = Path(crash_log)
        self._presenter: Presenter = presenter or self._show_dialog
        self._dedupe_seconds = dedupe_seconds
        self._max_dialogs = max_dialogs
        self._last_shown: Dict[str, float] = {}
        self._shown = 0
        self._suppressed = 0
        self._presenting = False
        # Forced queued delivery: the dialog opens after the failing slot/paint handler has
        # unwound, never re-entrantly inside it, and always on this object's (GUI) thread.
        self._report.connect(self._on_report, Qt.ConnectionType.QueuedConnection)

    @property
    def shown_count(self) -> int:
        return self._shown

    @property
    def suppressed_count(self) -> int:
        return self._suppressed

    def notify(self, exc_type: Type[BaseException], exc: Optional[BaseException],
               tb: Optional[TracebackType], origin: str) -> None:
        """logging_setup notifier. Safe to call from any thread; never raises."""
        key = logging_setup.exception_signature(exc_type, tb)
        summary = f"{getattr(exc_type, '__name__', exc_type)}: {exc}" if exc is not None \
            else str(getattr(exc_type, "__name__", exc_type))
        summary = f"[{origin}] {summary}"[:_SUMMARY_MAX_CHARS]
        details = "".join(traceback.format_exception(exc_type, exc, tb))
        try:
            self._report.emit(key, summary, details)
        except RuntimeError as err:  # C++ object already deleted during application shutdown
            _log.debug("Error dialog skipped during shutdown: %s", err)

    def present_now(self, summary: str, details: str) -> None:
        """Synchronous presentation for start-up failures, before the event loop runs."""
        self._presenter(summary[:_SUMMARY_MAX_CHARS], details)

    @Slot(str, str, str)
    def _on_report(self, key: str, summary: str, details: str) -> None:
        now = time.monotonic()
        last = self._last_shown.get(key)
        reason = None
        if self._presenting:
            reason = "another error dialog is open"
        elif self._shown >= self._max_dialogs:
            reason = f"dialog cap ({self._max_dialogs}) reached"
        elif last is not None and now - last < self._dedupe_seconds:
            reason = "duplicate within de-duplication window"
        if reason is not None:
            self._suppressed += 1
            _log.info("Error dialog suppressed (%s): %s", reason, summary)
            return
        self._last_shown[key] = now
        self._shown += 1
        self._presenting = True
        try:
            self._presenter(summary, details)
        except Exception:  # a failing dialog must not recurse into the excepthook
            _log.exception("Error dialog presenter failed")
        finally:
            self._presenting = False

    def _show_dialog(self, summary: str, details: str) -> None:
        box = QMessageBox(QApplication.activeWindow())
        box.setIcon(QMessageBox.Icon.Critical)
        box.setWindowTitle("Unexpected error")
        box.setText("Something went wrong, but the app is still running.\n\n" + summary)
        box.setInformativeText("The details were saved to:\n" + str(self._crash_log) +
                               "\n\nPlease send that file so it can be fixed.")
        box.setDetailedText(details)
        box.exec()


_QT_LEVELS = {
    QtMsgType.QtDebugMsg: logging.DEBUG,
    QtMsgType.QtInfoMsg: logging.INFO,
    QtMsgType.QtWarningMsg: logging.WARNING,
    QtMsgType.QtCriticalMsg: logging.ERROR,
    QtMsgType.QtFatalMsg: logging.CRITICAL,
}


def _qt_message_handler(mode, context, message) -> None:
    """Qt message sink. Must never raise: Qt calls it from C++ on arbitrary threads."""
    try:
        level = _QT_LEVELS.get(mode, logging.WARNING)
        where = ""
        source = getattr(context, "file", None)
        if source:
            where = f" ({source}:{getattr(context, 'line', '?')})"
        _qt_log.log(level, "%s%s", message, where)
        if mode == QtMsgType.QtFatalMsg:
            logging_setup.flush_all()  # Qt aborts the process when this handler returns
    except Exception:  # raising here would re-enter Qt's message machinery
        pass


def install_qt_message_handler() -> None:
    """Route Qt's internal messages to the 'qt' logger."""
    qInstallMessageHandler(_qt_message_handler)


def install_qt_error_reporting(app: QApplication, crash_log: Path) -> ErrorReporter:
    """Create the GUI-thread ErrorReporter (parented to `app`), register it as the
    logging_setup notifier and install the Qt message handler. Call once, on the GUI thread,
    after QApplication exists."""
    reporter = ErrorReporter(crash_log, parent=app)
    logging_setup.set_error_notifier(reporter.notify)
    install_qt_message_handler()
    _log.info("Qt error reporting installed (crash log: %s)", crash_log)
    return reporter
