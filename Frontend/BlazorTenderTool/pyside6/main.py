"""Entry point. Run from this folder:  python main.py  (or double-click run.bat)

Start-up order is deliberate:
  1. settings, logging and faulthandler BEFORE Qt is imported, so a native crash while the
     PySide6 binaries load is still captured in faulthandler.log;
  2. sys / threading / unraisable exception hooks (log-only until a QApplication exists);
  3. QApplication, then the Qt bridge: GUI-thread error dialogs + Qt message routing;
  4. the main window. A failure while building it is shown synchronously, because the
     event loop that would deliver a queued error dialog is not running yet.
"""
from __future__ import annotations

import faulthandler
import sys

if sys.stderr is not None:  # windowed launches have no stderr; logging_setup re-targets to a file
    faulthandler.enable()

import logging
from typing import Union

from core.logging_setup import LogPaths, configure_logging, install_exception_hooks, report_exception
from core.settings import Settings, SettingsError, ensure_local_dirs, get_settings

_log = logging.getLogger("main")


def _bootstrap_diagnostics() -> "tuple[Settings, LogPaths]":
    """Resolve settings, create local folders, start logging and install exception hooks.

    Raises:
        SettingsError: settings are invalid or the local folders cannot be created.
        OSError: the log file cannot be opened.
    """
    settings = get_settings()
    ensure_local_dirs(settings)
    paths = configure_logging(settings.log_dir, level=settings.log_level)
    install_exception_hooks()
    _log.info("Tender Tool starting: app_home=%s source_root=%s lan_audit_dir=%s",
              settings.app_home, settings.source_root, settings.lan_audit_dir or "<disabled>")
    for note in settings.notes:
        _log.warning(note)
    return settings, paths


def main() -> Union[int, str]:
    try:
        _settings, paths = _bootstrap_diagnostics()
    except (SettingsError, OSError) as exc:
        return f"Tender Tool cannot start: {exc}"

    try:
        from PySide6.QtWidgets import QApplication
        from PySide6.QtGui import QFont
    except ImportError:
        _log.critical("PySide6 import failed", exc_info=True)
        return "PySide6 is not installed. Run:  python -m pip install PySide6"

    app = QApplication(sys.argv)
    from ui.error_reporting import install_qt_error_reporting
    reporter = install_qt_error_reporting(app, paths.crash_log)

    try:
        from ui.main_window import MainWindow
        from ui.style import build_stylesheet
        # Explicit point-sized base font so Qt never derives a size of -1
        # (avoids the 'QFont::setPointSize <= 0' console warning).
        app.setFont(QFont("Segoe UI", 10))
        app.setStyleSheet(build_stylesheet())  # generates arrow assets, needs the app to exist
        win = MainWindow()
        win.show()
    except Exception:  # start-up boundary: report visibly, then exit non-zero
        exc_type, exc, tb = sys.exc_info()
        text = report_exception(exc_type, exc, tb, origin="startup", notify=False)
        reporter.present_now(f"[startup] {exc_type.__name__}: {exc}", text)
        return 1

    rc = app.exec()
    _log.info("Tender Tool exited with code %s", rc)
    return rc


if __name__ == "__main__":
    sys.exit(main())
