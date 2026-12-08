"""
ui/file_dialogs.py
------------------
Where the app's file dialogs start, and which folders users must never save into.

The app runs from %LOCALAPPDATA%\\TenderTool\\cache, which sync_and_run.py MIRRORS from J: on
every update. A dialog with no starting folder opens in that working folder, so files saved
there were deleted by the next update (a 373 KB .ttsave was lost this way). Dialogs now
start in Documents\\Tender Tool (or the folder last used this session), and saving into the
app's own folders is refused with an explanation.
"""
from __future__ import annotations

import logging
import os
from pathlib import Path
from typing import List, Optional

from PySide6.QtCore import QStandardPaths
from PySide6.QtWidgets import QMessageBox, QWidget

from core.settings import get_settings

_log = logging.getLogger(__name__)

USER_FOLDER_NAME = "Tender Tool"
_APP_DIR = Path(__file__).resolve().parents[1]
_last_dir: Optional[Path] = None


def user_documents_dir() -> Path:
    """Documents\\Tender Tool (created on demand). Falls back to the home folder."""
    base = QStandardPaths.writableLocation(QStandardPaths.StandardLocation.DocumentsLocation)
    folder = Path(base) / USER_FOLDER_NAME if base else Path.home()
    try:
        folder.mkdir(parents=True, exist_ok=True)
    except OSError as exc:
        _log.warning("Cannot create %s (%s); dialogs will start in the home folder", folder, exc)
        return Path.home()
    return folder


def start_dir() -> Path:
    """Folder a dialog should open in: the last folder used this session, else Documents."""
    if _last_dir is not None and _last_dir.is_dir() and not is_protected(_last_dir):
        return _last_dir
    return user_documents_dir()


def remember(folder: Path) -> None:
    """Record the folder the user just used, so the next dialog opens there."""
    global _last_dir
    folder = Path(folder)
    if folder.is_dir() and not is_protected(folder):
        _last_dir = folder


def protected_roots() -> List[Path]:
    """Folders users must not save into: the running app folder (the local cache in
    production), the whole local app home (cache, autosave, logs) and the J: deployment."""
    settings = get_settings()
    return [_APP_DIR, settings.app_home, settings.source_root]


def _norm(path: Path) -> str:
    try:
        resolved = Path(path).resolve()
    except OSError:
        resolved = Path(os.path.abspath(path))
    return os.path.normcase(str(resolved)).rstrip("\\/")


def is_protected(folder: Path) -> bool:
    """True if `folder` is, or is inside, one of protected_roots()."""
    target = _norm(folder)
    for root in protected_roots():
        base = _norm(root)
        if target == base or target.startswith(base + os.sep):
            return True
    return False


def confirm_safe_location(parent: Optional[QWidget], folder: Path) -> bool:
    """Refuse (with a message) to save into a protected folder. Returns True if allowed."""
    if not is_protected(folder):
        return True
    _log.warning("Refused save into protected folder %s", folder)
    QMessageBox.warning(
        parent, "Choose another folder",
        f"{folder}\n\nis one of the Tender Tool's own program folders. Files saved here are "
        "deleted automatically when the app updates.\n\n"
        f"Please save to another folder, for example:\n{user_documents_dir()}")
    return False
