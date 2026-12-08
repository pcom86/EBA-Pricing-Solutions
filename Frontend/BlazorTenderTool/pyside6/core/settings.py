"""
core/settings.py
----------------
Runtime configuration for the Tender Tool: filesystem locations and logging level.

Pure stdlib, no Qt, no network access. Every value resolves in this order:

    1. an explicit environment variable (lets DEV sandboxes and tests redirect paths
       without code edits),
    2. a value derived from the launcher-provided source root (sync_and_run.py),
    3. the built-in default, which reproduces the historical hard-coded behaviour
       byte-for-byte so existing autosave/recovery files keep being found.

Environment variables
    TENDERTOOL_HOME            local app folder        (default %LOCALAPPDATA%\\TenderTool)
    TENDERTOOL_SOURCE_ROOT     J: deployment folder    (default: the shared tender_tool folder)
    TENDERTOOL_LAN_AUDIT_DIR   LAN autosave audit dir  (default <source root>\\Autosave Audit;
                               set to off / none / 0 / disabled to switch the LAN copy off)
    TENDERTOOL_LOG_LEVEL       DEBUG / INFO / WARNING / ERROR   (default INFO)

Validation is syntactic only (absolute paths, known log level). The LAN share is never
touched here: J: latency must not be paid on the start-up path.
"""
from __future__ import annotations

import functools
import logging
import os
from dataclasses import dataclass
from pathlib import Path
from typing import Mapping, Optional, Tuple

ENV_HOME = "TENDERTOOL_HOME"
ENV_SOURCE_ROOT = "TENDERTOOL_SOURCE_ROOT"
ENV_LAN_AUDIT_DIR = "TENDERTOOL_LAN_AUDIT_DIR"
ENV_LOG_LEVEL = "TENDERTOOL_LOG_LEVEL"

APP_FOLDER_NAME = "TenderTool"
AUTOSAVE_SUBDIR = "autosave"
LOG_SUBDIR = "logs"
LAN_AUDIT_SUBDIR = "Autosave Audit"

# When the launcher starts the cached application it explicitly sets
# TENDERTOOL_SOURCE_ROOT to the deployment source. The direct-run default is
# the repository root, one level above the pyside6 application root.
DEFAULT_SOURCE_ROOT = Path(__file__).resolve().parents[2]

_DISABLED_TOKENS = frozenset({"0", "off", "none", "disabled", "false"})
_LOG_LEVELS = {"DEBUG": logging.DEBUG, "INFO": logging.INFO, "WARNING": logging.WARNING,
               "ERROR": logging.ERROR, "CRITICAL": logging.CRITICAL}


class SettingsError(RuntimeError):
    """Configuration is unusable (relative path, local folder cannot be created, ...)."""


@dataclass(frozen=True)
class Settings:
    """Resolved, validated runtime configuration. Immutable by construction."""

    app_home: Path
    autosave_dir: Path
    log_dir: Path
    source_root: Path
    lan_audit_dir: Optional[Path]
    log_level: int
    notes: Tuple[str, ...] = ()


def _absolute(raw: str, env_name: str) -> Path:
    path = Path(os.path.expandvars(os.path.expanduser(raw.strip())))
    if not path.is_absolute():
        raise SettingsError(f"{env_name} must be an absolute path, got {raw!r}")
    return path


def load_settings(environ: Optional[Mapping[str, str]] = None) -> Settings:
    """Resolve settings from `environ` (defaults to os.environ). Pure: creates nothing.

    Raises:
        SettingsError: an override is present but not an absolute path.
    """
    env = os.environ if environ is None else environ
    notes = []

    home_raw = (env.get(ENV_HOME) or "").strip()
    if home_raw:
        app_home = _absolute(home_raw, ENV_HOME)
    else:
        # Identical to the historical dataio/autosave.py resolution, so recovery files
        # written by earlier versions remain discoverable.
        base = env.get("LOCALAPPDATA") or os.path.expanduser("~")
        app_home = Path(base) / APP_FOLDER_NAME

    src_raw = (env.get(ENV_SOURCE_ROOT) or "").strip()
    source_root = _absolute(src_raw, ENV_SOURCE_ROOT) if src_raw else DEFAULT_SOURCE_ROOT

    lan_raw = env.get(ENV_LAN_AUDIT_DIR)
    if lan_raw is None or not lan_raw.strip():
        lan_audit_dir: Optional[Path] = source_root / LAN_AUDIT_SUBDIR
    elif lan_raw.strip().lower() in _DISABLED_TOKENS:
        lan_audit_dir = None
        notes.append(f"LAN autosave audit copy disabled via {ENV_LAN_AUDIT_DIR}.")
    else:
        lan_audit_dir = _absolute(lan_raw, ENV_LAN_AUDIT_DIR)

    level_raw = (env.get(ENV_LOG_LEVEL) or "INFO").strip().upper()
    log_level = _LOG_LEVELS.get(level_raw)
    if log_level is None:
        notes.append(f"Unknown {ENV_LOG_LEVEL}={level_raw!r}; using INFO.")
        log_level = logging.INFO

    return Settings(
        app_home=app_home,
        autosave_dir=app_home / AUTOSAVE_SUBDIR,
        log_dir=app_home / LOG_SUBDIR,
        source_root=source_root,
        lan_audit_dir=lan_audit_dir,
        log_level=log_level,
        notes=tuple(notes),
    )


@functools.lru_cache(maxsize=1)
def get_settings() -> Settings:
    """Process-wide settings from os.environ, resolved once. Tests call reset_settings_cache()."""
    return load_settings()


def reset_settings_cache() -> None:
    """Forget the cached settings so the next get_settings() re-reads the environment."""
    get_settings.cache_clear()


def ensure_local_dirs(settings: Settings) -> None:
    """Create the LOCAL folders the app writes to. Never touches the LAN share.

    Raises:
        SettingsError: a local folder cannot be created (permissions, invalid drive).
    """
    for folder in (settings.app_home, settings.autosave_dir, settings.log_dir):
        try:
            folder.mkdir(parents=True, exist_ok=True)
        except OSError as exc:
            raise SettingsError(f"Cannot create local folder {folder}: {exc}") from exc
