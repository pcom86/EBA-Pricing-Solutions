from __future__ import annotations

import os
import sqlite3
import time
from collections.abc import Iterator
from contextlib import contextmanager
from dataclasses import dataclass
from datetime import UTC, datetime, timedelta
from pathlib import Path
from uuid import UUID

DOTNET_EPOCH_TICKS = 621_355_968_000_000_000
TICKS_PER_SECOND = 10_000_000
DEFAULT_MAX_SNAPSHOT_BYTES = 64 * 1024 * 1024


class AutosaveConflict(Exception):
    pass


class AutosaveNotFound(Exception):
    pass


class AutosavePayloadTooLarge(Exception):
    pass


class InvalidAutosavePayload(Exception):
    pass


@dataclass(frozen=True)
class AutosaveMetadata:
    workspace_id: str
    version: int
    saved_at_ticks: int


@dataclass(frozen=True)
class AutosaveSnapshot(AutosaveMetadata):
    lease_until_ticks: int
    snapshot: bytes


def _positive_environment_integer(name: str, default: int) -> int:
    value = os.environ.get(name)
    if value is None:
        return default
    try:
        parsed = int(value)
    except ValueError as exc:
        raise ValueError(f"{name} must be a positive integer") from exc
    if parsed < 1:
        raise ValueError(f"{name} must be a positive integer")
    return parsed


def default_database_path() -> Path:
    configured = os.environ.get("GAP_AUTOSAVE_DATABASE_PATH")
    if configured:
        return Path(configured).expanduser().resolve()
    local_app_data = os.environ.get("LOCALAPPDATA")
    if local_app_data:
        return Path(local_app_data) / "TenderTool" / "api-autosaves.sqlite3"
    return Path.home() / ".local" / "share" / "TenderTool" / "api-autosaves.sqlite3"


def utc_ticks() -> int:
    return DOTNET_EPOCH_TICKS + time.time_ns() // 100


def ticks_to_datetime(ticks: int) -> datetime:
    seconds, remainder = divmod(ticks - DOTNET_EPOCH_TICKS, TICKS_PER_SECOND)
    return datetime.fromtimestamp(seconds, UTC) + timedelta(
        microseconds=remainder // 10
    )


class AutosaveStore:
    def __init__(
        self,
        database_path: str | Path | None = None,
        *,
        retention_days: int | None = None,
        lease_seconds: int | None = None,
        maximum_snapshot_bytes: int | None = None,
    ) -> None:
        self.database_path = (
            Path(database_path).expanduser().resolve()
            if database_path is not None
            else default_database_path()
        )
        self.retention_days = (
            retention_days
            if retention_days is not None
            else _positive_environment_integer("GAP_AUTOSAVE_RETENTION_DAYS", 30)
        )
        self.lease_seconds = (
            lease_seconds
            if lease_seconds is not None
            else _positive_environment_integer("GAP_AUTOSAVE_LEASE_SECONDS", 120)
        )
        self.maximum_snapshot_bytes = (
            maximum_snapshot_bytes
            if maximum_snapshot_bytes is not None
            else _positive_environment_integer(
                "GAP_AUTOSAVE_MAX_SNAPSHOT_BYTES",
                DEFAULT_MAX_SNAPSHOT_BYTES,
            )
        )
        if min(self.retention_days, self.lease_seconds, self.maximum_snapshot_bytes) < 1:
            raise ValueError("Autosave retention, lease, and size limits must be positive")
        self.database_path.parent.mkdir(parents=True, exist_ok=True)
        self._initialize()

    @contextmanager
    def _connection(self) -> Iterator[sqlite3.Connection]:
        connection = sqlite3.connect(str(self.database_path), timeout=30)
        connection.row_factory = sqlite3.Row
        try:
            yield connection
        finally:
            connection.close()

    def _initialize(self) -> None:
        with self._connection() as connection:
            connection.execute("PRAGMA journal_mode=WAL")
            connection.executescript(
                """
                CREATE TABLE IF NOT EXISTS autosaves (
                    workspace_id TEXT PRIMARY KEY,
                    version INTEGER NOT NULL,
                    saved_at_ticks INTEGER NOT NULL,
                    lease_until_ticks INTEGER NOT NULL,
                    snapshot BLOB NOT NULL
                );
                CREATE INDEX IF NOT EXISTS ix_autosaves_saved_at_ticks
                    ON autosaves (saved_at_ticks);
                CREATE TABLE IF NOT EXISTS autosave_migrations (
                    source_fingerprint TEXT PRIMARY KEY,
                    completed_at_ticks INTEGER NOT NULL
                );
                """
            )

    def save(
        self,
        workspace_id: UUID,
        expected_version: int | None,
        snapshot: bytes,
    ) -> AutosaveMetadata:
        self._validate_snapshot(snapshot)
        workspace_key = str(workspace_id)
        now = utc_ticks()
        lease_until = now + self.lease_seconds * TICKS_PER_SECOND
        cutoff = now - self.retention_days * 24 * 60 * 60 * TICKS_PER_SECOND

        with self._connection() as connection:
            connection.execute("BEGIN IMMEDIATE")
            current = connection.execute(
                "SELECT version FROM autosaves WHERE workspace_id = ?",
                (workspace_key,),
            ).fetchone()
            current_version = current["version"] if current is not None else None
            if current_version != expected_version:
                connection.rollback()
                raise AutosaveConflict(
                    "The autosave changed in another session. The previous snapshot was kept."
                )
            version = 1 if current_version is None else current_version + 1
            connection.execute(
                """
                INSERT INTO autosaves
                    (workspace_id, version, saved_at_ticks, lease_until_ticks, snapshot)
                VALUES (?, ?, ?, ?, ?)
                ON CONFLICT(workspace_id) DO UPDATE SET
                    version = excluded.version,
                    saved_at_ticks = excluded.saved_at_ticks,
                    lease_until_ticks = excluded.lease_until_ticks,
                    snapshot = excluded.snapshot
                """,
                (workspace_key, version, now, lease_until, snapshot),
            )
            self._prune(connection, now, cutoff)
            connection.commit()
        return AutosaveMetadata(workspace_key, version, now)

    def list_recoverable(self) -> list[AutosaveMetadata]:
        now = utc_ticks()
        cutoff = now - self.retention_days * 24 * 60 * 60 * TICKS_PER_SECOND
        with self._connection() as connection:
            connection.execute("BEGIN IMMEDIATE")
            self._prune(connection, now, cutoff)
            rows = connection.execute(
                """
                SELECT workspace_id, version, saved_at_ticks
                FROM autosaves
                WHERE lease_until_ticks <= ? AND saved_at_ticks > ?
                ORDER BY saved_at_ticks DESC, workspace_id ASC
                """,
                (now, cutoff),
            ).fetchall()
            connection.commit()
        return [
            AutosaveMetadata(row["workspace_id"], row["version"], row["saved_at_ticks"])
            for row in rows
        ]

    def get_recoverable(self, workspace_id: UUID, version: int) -> AutosaveSnapshot:
        now = utc_ticks()
        cutoff = now - self.retention_days * 24 * 60 * 60 * TICKS_PER_SECOND
        with self._connection() as connection:
            row = connection.execute(
                """
                SELECT workspace_id, version, saved_at_ticks, lease_until_ticks, snapshot
                FROM autosaves
                WHERE workspace_id = ? AND version = ?
                    AND lease_until_ticks <= ? AND saved_at_ticks > ?
                """,
                (str(workspace_id), version, now, cutoff),
            ).fetchone()
        if row is None:
            raise AutosaveNotFound(
                "The autosave changed, expired or is still in use. Refresh recovery."
            )
        return AutosaveSnapshot(
            row["workspace_id"],
            row["version"],
            row["saved_at_ticks"],
            row["lease_until_ticks"],
            row["snapshot"],
        )

    def clear_recoverable(self, workspace_id: UUID, version: int) -> None:
        now = utc_ticks()
        cutoff = now - self.retention_days * 24 * 60 * 60 * TICKS_PER_SECOND
        with self._connection() as connection:
            connection.execute("BEGIN IMMEDIATE")
            result = connection.execute(
                """
                DELETE FROM autosaves
                WHERE workspace_id = ? AND version = ?
                    AND lease_until_ticks <= ? AND saved_at_ticks > ?
                """,
                (str(workspace_id), version, now, cutoff),
            )
            if result.rowcount != 1:
                connection.rollback()
                raise AutosaveNotFound(
                    "The autosave changed, expired or is still in use. Refresh recovery."
                )
            connection.commit()

    def release(self, workspace_id: UUID, version: int) -> None:
        now = utc_ticks()
        with self._connection() as connection:
            result = connection.execute(
                """
                UPDATE autosaves SET lease_until_ticks = ?
                WHERE workspace_id = ? AND version = ?
                """,
                (now, str(workspace_id), version),
            )
            if result.rowcount != 1:
                raise AutosaveConflict(
                    "The autosave changed before its session could be released."
                )
            connection.commit()

    def import_legacy(
        self,
        workspace_id: UUID,
        version: int,
        saved_at_ticks: int,
        lease_until_ticks: int,
        snapshot: bytes,
    ) -> bool:
        if version < 1 or saved_at_ticks < 1 or lease_until_ticks < 1:
            raise InvalidAutosavePayload("Legacy autosave metadata is invalid.")
        self._validate_snapshot(snapshot)
        workspace_key = str(workspace_id)
        with self._connection() as connection:
            connection.execute("BEGIN IMMEDIATE")
            row = connection.execute(
                """
                SELECT version, saved_at_ticks, lease_until_ticks, snapshot
                FROM autosaves WHERE workspace_id = ?
                """,
                (workspace_key,),
            ).fetchone()
            if row is not None:
                unchanged = (
                    row["version"] == version
                    and row["saved_at_ticks"] == saved_at_ticks
                    and row["lease_until_ticks"] == lease_until_ticks
                    and row["snapshot"] == snapshot
                )
                connection.rollback()
                if unchanged:
                    return False
                raise AutosaveConflict(
                    "A different autosave already exists for this workspace."
                )
            connection.execute(
                """
                INSERT INTO autosaves
                    (workspace_id, version, saved_at_ticks, lease_until_ticks, snapshot)
                VALUES (?, ?, ?, ?, ?)
                """,
                (workspace_key, version, saved_at_ticks, lease_until_ticks, snapshot),
            )
            connection.commit()
        return True

    def migration_completed(self, source_fingerprint: str) -> bool:
        with self._connection() as connection:
            return connection.execute(
                "SELECT 1 FROM autosave_migrations WHERE source_fingerprint = ?",
                (source_fingerprint,),
            ).fetchone() is not None

    def complete_migration(self, source_fingerprint: str) -> None:
        now = utc_ticks()
        with self._connection() as connection:
            connection.execute(
                """
                INSERT OR IGNORE INTO autosave_migrations
                    (source_fingerprint, completed_at_ticks)
                VALUES (?, ?)
                """,
                (source_fingerprint, now),
            )
            connection.commit()

    def _validate_snapshot(self, snapshot: bytes) -> None:
        if not snapshot:
            raise InvalidAutosavePayload("Autosave snapshot is empty.")
        if len(snapshot) > self.maximum_snapshot_bytes:
            raise AutosavePayloadTooLarge("Autosave snapshot exceeds the size limit.")

    def _prune(
        self,
        connection: sqlite3.Connection,
        now: int,
        cutoff: int,
    ) -> None:
        connection.execute(
            """
            DELETE FROM autosaves
            WHERE saved_at_ticks <= ? AND lease_until_ticks <= ?
            """,
            (cutoff, now),
        )
