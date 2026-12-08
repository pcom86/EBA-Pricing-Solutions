"""Run and run-quote persistence."""

from __future__ import annotations

from dataclasses import dataclass
from datetime import datetime, timezone
from uuid import UUID, uuid4


@dataclass(frozen=True, slots=True)
class RunVersions:
    engine_version_id: UUID | str
    basis_version_id: UUID | str
    assumption_version_id: UUID | str


def _id(value: UUID | str) -> str:
    return str(value)


def create_run(
    cursor,
    versions: RunVersions,
    *,
    correlation_id: UUID | str | None = None,
    requested_by: UUID | str | None = None,
    workbench_version: str | None = None,
) -> str:
    """Create one queued pricing run."""
    run_id = str(uuid4())
    correlation = str(correlation_id or uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.run (
            run_id,
            engine_version_id,
            basis_version_id,
            assumption_version_id,
            workbench_version,
            correlation_id,
            status_code,
            requested_by
        )
        VALUES (?, ?, ?, ?, ?, ?, 'QUEUED', ?)
        """,
        run_id,
        _id(versions.engine_version_id),
        _id(versions.basis_version_id),
        _id(versions.assumption_version_id),
        workbench_version,
        correlation,
        None if requested_by is None else _id(requested_by),
    )

    return run_id


def create_run_quote(
    cursor,
    *,
    run_id: UUID | str,
    quote_version_id: UUID | str,
    batch_slot: int,
    attempt_number: int = 1,
) -> str:
    """Create a single quote execution inside a batch."""
    if not 1 <= batch_slot <= 6:
        raise ValueError("batch_slot must be between 1 and 6")
    if attempt_number < 1:
        raise ValueError("attempt_number must be >= 1")

    run_quote_id = str(uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.run_quote (
            run_quote_id,
            run_id,
            quote_version_id,
            batch_slot,
            attempt_number,
            status_code
        )
        VALUES (?, ?, ?, ?, ?, 'QUEUED')
        """,
        run_quote_id,
        _id(run_id),
        _id(quote_version_id),
        batch_slot,
        attempt_number,
    )

    return run_quote_id


def append_status_event(
    cursor,
    *,
    run_id: UUID | str,
    status_code: str,
    sequence_number: int,
    run_quote_id: UUID | str | None = None,
    error_code: str | None = None,
    error_json: str | None = None,
    created_by: UUID | str | None = None,
) -> None:
    """Append one immutable execution-status event."""
    if sequence_number < 1:
        raise ValueError("sequence_number must be >= 1")

    cursor.execute(
        """
        INSERT INTO pricing.run_status_event (
            run_id,
            run_quote_id,
            status_code,
            error_code,
            error_json,
            sequence_number,
            created_by
        )
        VALUES (?, ?, ?, ?, ?, ?, ?)
        """,
        _id(run_id),
        None if run_quote_id is None else _id(run_quote_id),
        status_code,
        error_code,
        error_json,
        sequence_number,
        None if created_by is None else _id(created_by),
    )


def complete_run_quote(
    cursor,
    *,
    run_quote_id: UUID | str,
    status_code: str,
    error_code: str | None = None,
    error_summary: str | None = None,
) -> None:
    """Set terminal state for one quote execution."""
    if status_code not in {"COMPLETED", "FAILED", "CANCELLED"}:
        raise ValueError(
            "run quote terminal status must be COMPLETED, FAILED, or CANCELLED"
        )

    cursor.execute(
        """
        UPDATE pricing.run_quote
        SET
            status_code = ?,
            error_code = ?,
            error_summary = ?,
            completed_at = SYSUTCDATETIME()
        WHERE run_quote_id = ?
        """,
        status_code,
        error_code,
        error_summary,
        _id(run_quote_id),
    )

    if cursor.rowcount != 1:
        raise LookupError(f"Unknown run_quote_id: {run_quote_id}")


def derive_run_status(cursor, run_id: UUID | str) -> str:
    """Derive terminal run state from quote execution states."""
    rows = cursor.execute(
        """
        SELECT status_code
        FROM pricing.run_quote
        WHERE run_id = ?
        """,
        _id(run_id),
    ).fetchall()

    if not rows:
        raise ValueError("Cannot derive status for a run with no run quotes")

    statuses = {row.status_code for row in rows}

    if statuses == {"COMPLETED"}:
        return "COMPLETED"

    if statuses.issubset({"FAILED", "CANCELLED"}):
        return "FAILED"

    terminal = {"COMPLETED", "FAILED", "CANCELLED"}

    if statuses.issubset(terminal):
        return "PARTIAL"

    return "PRICING"


def complete_run(cursor, *, run_id: UUID | str) -> str:
    """Derive and persist current run status."""
    status = derive_run_status(cursor, run_id)

    completed_at = (
        datetime.now(timezone.utc)
        if status in {"COMPLETED", "PARTIAL", "FAILED", "CANCELLED"}
        else None
    )

    cursor.execute(
        """
        UPDATE pricing.run
        SET status_code = ?, completed_at = ?
        WHERE run_id = ?
        """,
        status,
        completed_at,
        _id(run_id),
    )

    if cursor.rowcount != 1:
        raise LookupError(f"Unknown run_id: {run_id}")

    return status
