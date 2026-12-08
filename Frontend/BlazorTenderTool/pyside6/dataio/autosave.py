"""
dataio/autosave.py
-------------------
Crash-safe autosave for the in-memory SchemeState, on top of dataio/state_persistence.py's
save container format.

Local-first, LAN-second: every autosave writes synchronously and atomically to a LOCAL file
(fast, independent of J: latency), then hands the SAME bytes to a single background worker
that copies them to the LAN audit folder. The LAN copy never blocks the UI thread and its
failure never raises into the caller - it is an audit convenience copy, not the primary save.

Guarantees
    * Atomic local and LAN writes: temp file + fsync + os.replace. A crash or a killed daemon
      thread can leave an orphaned ".autosave_tmp_*" file, never a truncated autosave.
    * The LAN worker receives bytes, not a path, so it never holds the local file open while
      the next autosave replaces it (on Windows that open handle made os.replace fail).
    * Pushes are serialised and coalesced (latest wins): a slow share cannot pile up threads
      or interleave two writers on the same audit file.
    * Each running session holds an OS lock on autosave_<id>.lock. Recovery only offers
      files whose session lock is free, so a second running instance's live autosave is
      never offered for recovery (or deleted) by another instance.
    * Failures are logged; write_autosave() raises AutosaveError so the UI can surface it.

One autosave file per running app session; the session id is a fresh uuid4 baked into the
file name. Pure Python, no Qt - the debounce timer and recovery prompt live in
ui/main_window.py.
"""
from __future__ import annotations

import logging
import os
import sys
import tempfile
import threading
import time
import uuid
from pathlib import Path
from typing import List, Optional, Tuple

from core.settings import get_settings
from core.settings import APP_FOLDER_NAME as _APP_FOLDER_NAME  # noqa: F401  (legacy name)
from core.settings import AUTOSAVE_SUBDIR as _AUTOSAVE_SUBDIR  # noqa: F401  (legacy name)
from dataio.state_persistence import save_state_bytes, load_state_file
from dataio.state_persistence import save_state_json, load_state_json  # noqa: F401  (legacy re-export)
from datetime import datetime

_log = logging.getLogger(__name__)

_SESSION_ID = uuid.uuid4().hex[:12]
_TMP_PREFIX = ".autosave_tmp_"
_REPLACE_ATTEMPTS = 6
_REPLACE_BACKOFF_S = 0.05

# LAN audit copy destination (None = disabled). Resolved from core.settings; kept as a module
# attribute for backward compatibility and so tests can redirect it.
LAN_AUDIT_DIR: Optional[Path] = get_settings().lan_audit_dir

__all__ = [
    "AutosaveError", "LAN_AUDIT_DIR", "atomic_write_bytes", "clear_autosave",
    "current_session_path", "list_recoverable_autosaves", "load_autosave",
    "push_to_lan_blocking", "write_autosave", "write_final_autosave",
    "archive_autosave", "archive_dir",
]


class AutosaveError(RuntimeError):
    """An autosave could not be serialised or written locally."""


# ── Paths ────────────────────────────────────────────────────────────────────

def _local_autosave_dir() -> Path:
    d = get_settings().autosave_dir
    d.mkdir(parents=True, exist_ok=True)
    return d


def _filename_for(session_id: str) -> str:
    return f"autosave_{session_id}.ttsave"


def _lock_path_for(autosave_path: Path) -> Path:
    return autosave_path.with_name(autosave_path.stem + ".lock")


def current_session_path() -> Path:
    return _local_autosave_dir() / _filename_for(_SESSION_ID)


# ── Atomic writes ────────────────────────────────────────────────────────────

def _discard(tmp_name: str) -> None:
    try:
        os.remove(tmp_name)
    except FileNotFoundError:
        pass
    except OSError as exc:
        _log.debug("Could not remove temp file %s: %s", tmp_name, exc)


def _replace_with_retry(src: str, dst: Path) -> None:
    """os.replace with a short retry: on Windows a reader (antivirus, OneDrive, a user's
    Explorer preview) holding the target open makes the rename fail transiently."""
    delay = _REPLACE_BACKOFF_S
    for attempt in range(1, _REPLACE_ATTEMPTS + 1):
        try:
            os.replace(src, str(dst))
            return
        except PermissionError:
            if attempt == _REPLACE_ATTEMPTS:
                raise
            time.sleep(delay)
            delay *= 2


def atomic_write_bytes(path: Path, data: bytes) -> None:
    """Write `data` to `path` atomically (temp file in the same folder, fsync, replace).

    Raises:
        OSError: the folder is unwritable or the replace keeps failing.
    """
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    fd, tmp_name = tempfile.mkstemp(dir=str(path.parent), prefix=_TMP_PREFIX)
    try:
        with os.fdopen(fd, "wb") as fh:
            fh.write(data)
            fh.flush()
            os.fsync(fh.fileno())
        _replace_with_retry(tmp_name, path)
    except BaseException:
        _discard(tmp_name)
        raise


def _atomic_write_bytes(path: Path, data: bytes) -> None:
    """Backward-compatible alias of atomic_write_bytes()."""
    atomic_write_bytes(path, data)


def _atomic_write(path: Path, text: str) -> None:
    """Backward-compatible text variant (UTF-8)."""
    atomic_write_bytes(path, text.encode("utf-8"))


# ── Session lock (live-session detection for recovery) ───────────────────────

if sys.platform == "win32":
    import msvcrt

    def _try_lock(fd: int) -> bool:
        os.lseek(fd, 0, os.SEEK_SET)
        try:
            msvcrt.locking(fd, msvcrt.LK_NBLCK, 1)
            return True
        except OSError:
            return False

    def _unlock(fd: int) -> None:
        os.lseek(fd, 0, os.SEEK_SET)
        msvcrt.locking(fd, msvcrt.LK_UNLCK, 1)
else:
    import fcntl

    def _try_lock(fd: int) -> bool:
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
            return True
        except OSError:
            return False

    def _unlock(fd: int) -> None:
        fcntl.flock(fd, fcntl.LOCK_UN)


_session_lock_fd: Optional[int] = None
_session_lock_guard = threading.Lock()


def _open_lock_file(lock_path: Path) -> int:
    fd = os.open(str(lock_path), os.O_RDWR | os.O_CREAT, 0o600)
    if os.fstat(fd).st_size == 0:
        os.write(fd, b"\0")
    return fd


def _acquire_session_lock() -> None:
    """Hold this session's lock for the life of the process (idempotent, never raises).

    If the lock cannot be taken the only consequence is that another instance may offer
    this session's file for recovery - logged, not fatal.
    """
    global _session_lock_fd
    with _session_lock_guard:
        if _session_lock_fd is not None:
            return
        try:
            lock_path = _lock_path_for(current_session_path())
            fd = _open_lock_file(lock_path)
        except OSError as exc:
            _log.warning("Session lock unavailable: %s", exc)
            return
        if _try_lock(fd):
            _session_lock_fd = fd
        else:
            os.close(fd)
            _log.warning("Session lock %s is held by another process", lock_path)


def _release_session_lock() -> None:
    global _session_lock_fd
    with _session_lock_guard:
        fd, _session_lock_fd = _session_lock_fd, None
    if fd is None:
        return
    try:
        _unlock(fd)
    except OSError as exc:
        _log.debug("Session unlock failed: %s", exc)
    finally:
        os.close(fd)


def _session_is_live(autosave_path: Path) -> bool:
    """True when another running process holds the lock paired with `autosave_path`."""
    lock_path = _lock_path_for(autosave_path)
    if not lock_path.exists():
        return False
    try:
        fd = os.open(str(lock_path), os.O_RDWR)
    except OSError:
        return False  # unreadable lock file: treat the session as dead (recoverable)
    try:
        if _try_lock(fd):
            _unlock(fd)
            return False
        return True
    finally:
        os.close(fd)


# ── LAN audit copy ───────────────────────────────────────────────────────────

def _push_bytes_to_lan(name: str, data: bytes) -> bool:
    """Synchronously write `data` to LAN_AUDIT_DIR/name. Never raises; returns success."""
    target_dir = LAN_AUDIT_DIR
    if target_dir is None:
        return True
    try:
        atomic_write_bytes(Path(target_dir) / name, data)
    except OSError as exc:
        _LAN_HEALTH.record_failure(exc)
        return False
    except Exception:  # worker-thread boundary: anything unexpected is logged, never fatal
        _log.exception("Unexpected error copying %s to the LAN audit folder", name)
        return False
    _LAN_HEALTH.record_success()
    return True


class _LanHealth:
    """Logs LAN failures on state transitions only, so an unreachable J: share produces one
    warning per outage instead of one per autosave tick."""

    def __init__(self) -> None:
        self._lock = threading.Lock()
        self._healthy = True
        self._failures = 0

    def record_failure(self, exc: BaseException) -> None:
        with self._lock:
            first = self._healthy
            self._healthy = False
            self._failures += 1
            count = self._failures
        if first:
            _log.warning("LAN audit copy failed (%s); will keep retrying silently", exc)
        else:
            _log.debug("LAN audit copy still failing (%d): %s", count, exc)

    def record_success(self) -> None:
        with self._lock:
            recovered = not self._healthy
            failures = self._failures
            self._healthy, self._failures = True, 0
        if recovered:
            _log.info("LAN audit copy recovered after %d failed attempt(s)", failures)


class _LanPusher:
    """Single background worker. submit() replaces any not-yet-started payload (latest wins);
    wait_for() blocks until a given submission - or a newer one - has been attempted."""

    def __init__(self) -> None:
        self._cv = threading.Condition()
        self._pending: Optional[Tuple[int, str, bytes]] = None
        self._submitted = 0
        self._completed = 0
        self._last_ok = True
        self._thread: Optional[threading.Thread] = None

    def submit(self, name: str, data: bytes) -> int:
        with self._cv:
            self._submitted += 1
            ticket = self._submitted
            self._pending = (ticket, name, data)
            if self._thread is None or not self._thread.is_alive():
                self._thread = threading.Thread(target=self._run, name="autosave-lan-push",
                                                daemon=True)
                self._thread.start()
            self._cv.notify_all()
            return ticket

    def wait_for(self, ticket: int, timeout: float) -> Optional[bool]:
        """True/False = attempt finished with that outcome; None = timed out."""
        deadline = time.monotonic() + max(timeout, 0.0)
        with self._cv:
            while self._completed < ticket:
                remaining = deadline - time.monotonic()
                if remaining <= 0:
                    return None
                self._cv.wait(remaining)
            return self._last_ok

    def _run(self) -> None:
        while True:
            with self._cv:
                while self._pending is None:
                    self._cv.wait()
                ticket, name, data = self._pending
                self._pending = None
            ok = _push_bytes_to_lan(name, data)
            with self._cv:
                self._completed = max(self._completed, ticket)
                self._last_ok = ok
                self._cv.notify_all()


_LAN_HEALTH = _LanHealth()
_PUSHER = _LanPusher()


def _push_to_lan(local_path: Path) -> None:
    """Backward-compatible synchronous copy of an existing local file. Never raises."""
    try:
        data = Path(local_path).read_bytes()
    except OSError as exc:
        _log.warning("Cannot read %s for LAN audit copy: %s", local_path, exc)
        return
    _push_bytes_to_lan(Path(local_path).name, data)


def _push_to_lan_background(local_path: Path) -> None:
    """Backward-compatible fire-and-forget copy of an existing local file. Never raises."""
    try:
        data = Path(local_path).read_bytes()
    except OSError as exc:
        _log.warning("Cannot read %s for LAN audit copy: %s", local_path, exc)
        return
    _PUSHER.submit(Path(local_path).name, data)


def push_to_lan_blocking(local_path: Optional[Path] = None, timeout_seconds: float = 5.0) -> bool:
    """Copy a local autosave to the LAN, waiting at most `timeout_seconds`. Never raises.

    Returns True only if the copy is confirmed written. On timeout the worker continues in
    the background; because LAN writes are atomic, process exit can at worst leave an
    orphaned temp file, never a truncated audit file.
    """
    path = Path(local_path) if local_path is not None else current_session_path()
    try:
        data = path.read_bytes()
    except FileNotFoundError:
        return False
    except OSError as exc:
        _log.warning("Cannot read %s for LAN audit copy: %s", path, exc)
        return False
    outcome = _PUSHER.wait_for(_PUSHER.submit(path.name, data), timeout_seconds)
    if outcome is None:
        _log.warning("LAN audit copy of %s not confirmed within %.1fs", path.name, timeout_seconds)
        return False
    return outcome


# ── Public API ───────────────────────────────────────────────────────────────

def _serialise(state) -> bytes:
    try:
        return save_state_bytes(state)
    except Exception as exc:  # serialiser runs arbitrary dataclass encoders: wrap with context
        raise AutosaveError(f"Could not serialise the session state: {type(exc).__name__}: {exc}") from exc


def _write_local(data: bytes) -> Path:
    try:
        path = current_session_path()
        _acquire_session_lock()
        atomic_write_bytes(path, data)
    except OSError as exc:
        raise AutosaveError(f"Could not write the local autosave file in "
                            f"{get_settings().autosave_dir}: {exc}") from exc
    return path


def write_autosave(state) -> Path:
    """Serialise `state`, write it atomically to this session's local autosave file and queue
    the same bytes for the LAN audit copy. Returns the local path.

    Raises:
        AutosaveError: serialisation or the LOCAL write failed (LAN failures never raise).
    """
    data = _serialise(state)
    path = _write_local(data)
    _PUSHER.submit(path.name, data)
    return path


def write_final_autosave(state, lan_timeout: float = 5.0) -> bool:
    """Exit-path autosave: local write, then wait up to `lan_timeout` for the LAN copy.

    Returns whether the LAN copy was confirmed.

    Raises:
        AutosaveError: serialisation or the LOCAL write failed. The caller must then keep the
            previous recovery file rather than clearing it.
    """
    data = _serialise(state)
    path = _write_local(data)
    outcome = _PUSHER.wait_for(_PUSHER.submit(path.name, data), lan_timeout)
    if outcome is None:
        _log.warning("LAN audit copy not confirmed within %.1fs on exit", lan_timeout)
        return False
    return outcome


def list_recoverable_autosaves() -> List[Path]:
    """Autosave files left behind by sessions that are no longer running. Newest first.

    Excludes this session's file and any file whose session lock is held by another live
    instance of the app.
    """
    d = _local_autosave_dir()
    mine = _filename_for(_SESSION_ID)
    found = []
    for pattern in ("autosave_*.ttsave", "autosave_*.json"):
        for path in d.glob(pattern):
            if path.name == mine or _session_is_live(path):
                continue
            try:
                found.append((path.stat().st_mtime, path))
            except FileNotFoundError:
                continue  # removed between listing and stat (e.g. cleared by its owner)
    found.sort(key=lambda item: item[0], reverse=True)
    return [path for _, path in found]


def load_autosave(path: Path):
    """Load a SchemeState from an autosave file. Raises ValueError (via state_persistence) if
    the file is from an incompatible app version, OSError if it cannot be read."""
    return load_state_file(path)


def clear_autosave(path: Optional[Path] = None) -> bool:
    """Delete an autosave file's LOCAL copy (default: this session's own) and its session lock.
    Never touches the LAN audit copy, which is a permanent record. Returns True if the file
    is gone afterwards. Never raises."""
    own = path is None or Path(path).name == _filename_for(_SESSION_ID)
    p = current_session_path() if path is None else Path(path)
    gone = True
    try:
        p.unlink()
    except FileNotFoundError:
        pass
    except OSError as exc:
        gone = False
        _log.warning("Could not delete autosave %s: %s", p, exc)
    if own:
        _release_session_lock()
    lock_path = _lock_path_for(p)
    if own or not _session_is_live(p):
        try:
            lock_path.unlink()
        except FileNotFoundError:
            pass
        except OSError as exc:
            _log.debug("Could not delete session lock %s: %s", lock_path, exc)
    return gone

# ── Archive of recovered / declined autosaves ────────────────────────────────

_ARCHIVE_SUBDIR = "archive"
ARCHIVE_KEEP = 30


def archive_dir() -> Path:
    """Local folder holding autosaves of ended sessions after the recovery prompt."""
    d = _local_autosave_dir() / _ARCHIVE_SUBDIR
    d.mkdir(parents=True, exist_ok=True)
    return d


def _prune_archive(folder: Path) -> None:
    try:
        files = sorted((p for p in folder.glob("autosave_*") if p.is_file()),
                       key=lambda p: p.stat().st_mtime, reverse=True)
    except OSError as exc:
        _log.debug("Could not list autosave archive %s: %s", folder, exc)
        return
    for stale in files[ARCHIVE_KEEP:]:
        try:
            stale.unlink()
        except OSError as exc:
            _log.debug("Could not prune archived autosave %s: %s", stale, exc)


def archive_autosave(path: Path) -> Optional[Path]:
    """Move an ENDED session's autosave into archive_dir() instead of deleting it (the newest
    ARCHIVE_KEEP files are kept). Refuses this session's own file and any file whose session
    is still running. Never raises; returns the archived path, or None if nothing was moved."""
    p = Path(path)
    if p.name == _filename_for(_SESSION_ID) or _session_is_live(p):
        _log.warning("Not archiving %s: it belongs to a running session", p.name)
        return None
    try:
        target = archive_dir() / f"{p.stem}_{datetime.now():%Y%m%d_%H%M%S}{p.suffix}"
        os.replace(p, target)
    except FileNotFoundError:
        return None
    except OSError as exc:
        _log.warning("Could not archive autosave %s: %s", p, exc)
        return None
    lock_path = _lock_path_for(p)
    try:
        lock_path.unlink()
    except FileNotFoundError:
        pass
    except OSError as exc:
        _log.debug("Could not delete session lock %s: %s", lock_path, exc)
    _prune_archive(target.parent)
    _log.info("Archived autosave %s -> %s", p.name, target)
    return target
# built-by: audit-b2
