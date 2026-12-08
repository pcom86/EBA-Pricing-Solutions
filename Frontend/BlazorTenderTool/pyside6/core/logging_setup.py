"""
core/logging_setup.py
---------------------
Process-wide logging and last-resort exception handling. Pure stdlib, no Qt.

configure_logging()
    One log file per app session (tendertool_<timestamp>_<pid>.log, size-capped and
    rotated) under the LOCAL log folder, plus stderr when a console exists. Per-session
    files avoid cross-process rotation clashes on Windows when two instances run at once.
    Old session files are pruned. Python warnings are routed into logging and
    faulthandler dumps native crashes (segfaults inside Qt) to faulthandler.log.

install_exception_hooks()
    sys.excepthook, threading.excepthook and sys.unraisablehook all funnel into
    report_exception(), which logs the traceback, appends it to last_error.log and then
    calls an optional notifier. The Qt layer (ui/error_reporting.py) registers a notifier
    that shows a dialog on the GUI thread; until then errors are log-only, so nothing here
    ever touches a widget from a worker thread.

Nothing in this module may raise out of a hook: every stage degrades to stderr.
"""
from __future__ import annotations

import atexit
import faulthandler
import logging
import logging.handlers
import os
import sys
import threading
import traceback
from dataclasses import dataclass
from datetime import datetime
from pathlib import Path
from types import TracebackType
from typing import Callable, List, Optional, TextIO, Type

_log = logging.getLogger(__name__)

SESSION_LOG_GLOB = "tendertool_*.log*"
SESSION_LOGS_TO_KEEP = 20
SESSION_LOG_MAX_BYTES = 5 * 1024 * 1024
SESSION_LOG_BACKUPS = 3
CRASH_LOG_NAME = "last_error.log"
CRASH_LOG_MAX_BYTES = 2 * 1024 * 1024
FAULT_LOG_NAME = "faulthandler.log"

_FORMAT = "%(asctime)s.%(msecs)03d %(levelname)-8s [%(threadName)s] %(name)s: %(message)s"
_DATEFMT = "%Y-%m-%d %H:%M:%S"
_HANDLER_TAG = "_tendertool_handler"

Notifier = Callable[[Type[BaseException], Optional[BaseException], Optional[TracebackType], str], None]


@dataclass(frozen=True)
class LogPaths:
    """Where this session's diagnostics are written."""

    log_dir: Path
    session_log: Path
    crash_log: Path
    fault_log: Path


_state_lock = threading.RLock()
_paths: Optional[LogPaths] = None
_fault_stream: Optional[TextIO] = None
_notifier: Optional[Notifier] = None


def _stderr(text: str) -> None:
    """Best-effort write to stderr; pythonw/windowed launches have sys.stderr = None."""
    stream = sys.stderr
    if stream is None:
        return
    try:
        stream.write(text if text.endswith("\n") else text + "\n")
        stream.flush()
    except (OSError, ValueError):
        pass  # stderr closed or detached: there is nowhere left to report to


def get_log_paths() -> Optional[LogPaths]:
    """The active LogPaths, or None before configure_logging() has run."""
    return _paths


def configure_logging(log_dir: Path, level: int = logging.INFO, *, console: bool = True) -> LogPaths:
    """Initialise root logging for this process. Idempotent: later calls return the first result.

    Raises:
        OSError: the log folder or session log file cannot be created. Callers treat this as
            fatal at start-up because running without diagnostics is what this module prevents.
    """
    global _paths
    with _state_lock:
        if _paths is not None:
            return _paths
        log_dir = Path(log_dir)
        log_dir.mkdir(parents=True, exist_ok=True)
        stamp = datetime.now().strftime("%Y%m%d_%H%M%S")
        paths = LogPaths(
            log_dir=log_dir,
            session_log=log_dir / f"tendertool_{stamp}_{os.getpid()}.log",
            crash_log=log_dir / CRASH_LOG_NAME,
            fault_log=log_dir / FAULT_LOG_NAME,
        )
        formatter = logging.Formatter(_FORMAT, _DATEFMT)
        root = logging.getLogger()
        root.setLevel(level)

        file_handler = logging.handlers.RotatingFileHandler(
            paths.session_log, maxBytes=SESSION_LOG_MAX_BYTES,
            backupCount=SESSION_LOG_BACKUPS, encoding="utf-8")
        file_handler.setFormatter(formatter)
        setattr(file_handler, _HANDLER_TAG, True)
        root.addHandler(file_handler)

        if console and sys.stderr is not None:
            console_handler = logging.StreamHandler(sys.stderr)
            console_handler.setFormatter(formatter)
            console_handler.setLevel(max(level, logging.INFO))
            setattr(console_handler, _HANDLER_TAG, True)
            root.addHandler(console_handler)

        logging.captureWarnings(True)
        _enable_faulthandler(paths.fault_log)
        _paths = paths
        removed = _prune_session_logs(log_dir, keep=SESSION_LOGS_TO_KEEP, current=paths.session_log)
        _log.info("Logging initialised: session_log=%s pid=%s python=%s pruned=%d",
                  paths.session_log, os.getpid(), sys.version.split()[0], removed)
        return paths


def shutdown_logging() -> None:
    """Flush and detach the handlers added by configure_logging() and stop faulthandler."""
    global _paths, _fault_stream
    with _state_lock:
        root = logging.getLogger()
        for handler in [h for h in root.handlers if getattr(h, _HANDLER_TAG, False)]:
            root.removeHandler(handler)
            handler.close()
        logging.captureWarnings(False)
        if _fault_stream is not None:
            faulthandler.disable()
            try:
                _fault_stream.close()
            except OSError:
                pass  # closing a log stream at shutdown: nothing actionable remains
            _fault_stream = None
            if sys.stderr is not None:
                faulthandler.enable()
        _paths = None


def flush_all() -> None:
    """Flush every root handler; used before Qt aborts on a fatal message."""
    for handler in logging.getLogger().handlers:
        try:
            handler.flush()
        except (OSError, ValueError):
            pass  # handler stream already closed during shutdown


def _enable_faulthandler(fault_log: Path) -> None:
    global _fault_stream
    try:
        stream = open(fault_log, "a", encoding="utf-8")
        stream.write(f"\n===== session pid={os.getpid()} started "
                     f"{datetime.now():%Y-%m-%d %H:%M:%S} =====\n")
        stream.flush()
        faulthandler.enable(file=stream, all_threads=True)
        _fault_stream = stream
        atexit.register(_close_faulthandler)
    except OSError as exc:
        _log.warning("faulthandler log unavailable (%s); native crashes go to stderr only", exc)
        if sys.stderr is not None:
            faulthandler.enable()


def _close_faulthandler() -> None:
    global _fault_stream
    if _fault_stream is None:
        return
    faulthandler.disable()
    try:
        _fault_stream.close()
    except OSError:
        pass  # interpreter is exiting
    _fault_stream = None


def _prune_session_logs(log_dir: Path, *, keep: int, current: Path) -> int:
    """Delete the oldest session log files beyond `keep`. Returns how many were removed."""
    try:
        files = [p for p in log_dir.glob(SESSION_LOG_GLOB) if p.is_file() and p != current]
        files.sort(key=lambda p: p.stat().st_mtime, reverse=True)
    except OSError as exc:
        _log.warning("Could not list old session logs in %s: %s", log_dir, exc)
        return 0
    removed = 0
    for stale in files[max(keep - 1, 0):]:
        try:
            stale.unlink()
            removed += 1
        except OSError as exc:  # typically another running instance still holds the file
            _log.debug("Kept old session log %s: %s", stale.name, exc)
    return removed


# ── Exception reporting ──────────────────────────────────────────────────────

def set_error_notifier(notifier: Optional[Notifier]) -> None:
    """Register the callable invoked after an uncaught exception has been logged.

    The notifier may be called from ANY thread; it must marshal UI work itself.
    """
    global _notifier
    with _state_lock:
        _notifier = notifier


def exception_signature(exc_type: Type[BaseException], tb: Optional[TracebackType]) -> str:
    """Stable identity for de-duplicating repeated errors: type + innermost frame location."""
    location = "?"
    if tb is not None:
        frames = traceback.extract_tb(tb)
        if frames:
            last = frames[-1]
            location = f"{os.path.basename(last.filename)}:{last.lineno}"
    return f"{getattr(exc_type, '__qualname__', exc_type)}@{location}"


def _append_crash_log(text: str) -> None:
    paths = _paths
    if paths is None:
        return
    try:
        crash = paths.crash_log
        if crash.exists() and crash.stat().st_size > CRASH_LOG_MAX_BYTES:
            os.replace(crash, crash.with_name(crash.name + ".1"))
        with open(crash, "a", encoding="utf-8") as fh:
            fh.write(text)
    except OSError as exc:
        _stderr(f"[logging_setup] could not write {paths.crash_log}: {exc}")


def report_exception(exc_type: Type[BaseException], exc: Optional[BaseException],
                     tb: Optional[TracebackType], origin: str, *, notify: bool = True) -> str:
    """Log an uncaught exception, persist it to last_error.log and notify the UI layer.

    Never raises. Returns the formatted traceback text.
    """
    try:
        text = "".join(traceback.format_exception(exc_type, exc, tb))
    except Exception as fmt_exc:  # a broken __str__ must not kill the hook itself
        text = f"{getattr(exc_type, '__name__', exc_type)}: <unformattable: {fmt_exc!r}>\n"
    try:
        _log.critical("Uncaught exception (%s)", origin, exc_info=(exc_type, exc, tb))
    except Exception as log_exc:  # logging misconfigured: fall back to raw stderr
        _stderr(f"[logging_setup] logging failed ({log_exc!r}); original error:\n{text}")
    if not _console_handler_active():
        _stderr(text)
    _append_crash_log(f"\n----- {datetime.now():%Y-%m-%d %H:%M:%S} [{origin}] pid={os.getpid()} -----\n{text}")
    notifier = _notifier
    if notify and notifier is not None:
        try:
            notifier(exc_type, exc, tb, origin)
        except Exception:  # the notifier is UI code; its failure must not mask the original
            _log.exception("Error notifier failed while reporting %s", origin)
    return text


def _console_handler_active() -> bool:
    """True when a handler installed here already echoes records to the live stderr."""
    return any(getattr(h, _HANDLER_TAG, False) and not isinstance(h, logging.FileHandler)
               and getattr(h, "stream", None) is sys.stderr for h in logging.getLogger().handlers)


def _sys_excepthook(exc_type: Type[BaseException], exc: BaseException,
                    tb: Optional[TracebackType]) -> None:
    if issubclass(exc_type, KeyboardInterrupt):
        sys.__excepthook__(exc_type, exc, tb)
        return
    report_exception(exc_type, exc, tb, origin="main thread")


def _threading_excepthook(args: "threading.ExceptHookArgs") -> None:
    if args.exc_type is SystemExit:
        return
    name = args.thread.name if args.thread is not None else "unknown"
    report_exception(args.exc_type, args.exc_value, args.exc_traceback, origin=f"thread '{name}'")


def _safe_repr(obj: object) -> str:
    try:
        return repr(obj)
    except Exception as exc:  # repr of a half-destroyed object can raise anything
        return f"<unrepresentable {type(obj).__name__}: {exc!r}>"


def _unraisable_hook(unraisable: "sys.UnraisableHookArgs") -> None:
    try:
        _log.warning("Unraisable exception: %s %s", unraisable.err_msg or "Exception ignored in",
                     _safe_repr(unraisable.object),
                     exc_info=(unraisable.exc_type, unraisable.exc_value, unraisable.exc_traceback))
    except Exception:  # last resort: defer to the interpreter's default behaviour
        sys.__unraisablehook__(unraisable)


def install_exception_hooks() -> None:
    """Route sys / threading / unraisable exceptions through report_exception()."""
    sys.excepthook = _sys_excepthook
    threading.excepthook = _threading_excepthook
    sys.unraisablehook = _unraisable_hook


def uninstall_exception_hooks() -> None:
    """Restore interpreter defaults (used by tests)."""
    sys.excepthook = sys.__excepthook__
    threading.excepthook = threading.__excepthook__
    sys.unraisablehook = sys.__unraisablehook__


def active_handler_files() -> List[Path]:
    """Files currently written by handlers this module installed (diagnostics/tests)."""
    out = []
    for handler in logging.getLogger().handlers:
        if getattr(handler, _HANDLER_TAG, False) and isinstance(handler, logging.FileHandler):
            out.append(Path(handler.baseFilename))
    return out
