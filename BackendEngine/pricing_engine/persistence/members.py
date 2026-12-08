"""Member identity, source-row lineage, and edit persistence.

This module deliberately does not perform member matching. Callers provide
an already-resolved identity and the matching evidence produced by the
existing pricing-engine logic.
"""

from __future__ import annotations

import json
import pyodbc
from dataclasses import dataclass
from datetime import date
from typing import Any, Mapping, Sequence
from uuid import UUID, uuid4


_ALLOWED_MATCH_METHODS = {
    "EXACT_ID",
    "EXACT_EMPLOYEE",
    "EXACT_DOB_NAME",
    "FUZZY",
    "MANUAL",
    "NEW",
    "UNRESOLVED",
}

_ALLOWED_EDIT_STATUSES = {
    "PROPOSED",
    "ACCEPTED",
    "REJECTED",
    "APPLIED",
}

_ALLOWED_EDIT_SOURCES = {
    "RULE",
    "MODEL",
    "MANUAL",
    "IMPORT",
    "SYSTEM",
}


def _uuid_text(value: UUID | str) -> str:
    """Return one canonical lowercase UUID string."""
    return str(UUID(str(value)))


def _optional_uuid_text(
    value: UUID | str | None,
) -> str | None:
    return None if value is None else _uuid_text(value)


def _optional_text(
    value: str | None,
    field: str,
    *,
    max_length: int,
) -> str | None:
    if value is None:
        return None

    if not isinstance(value, str):
        raise TypeError(f"{field} must be a string when supplied")

    normalized = value.strip()

    if not normalized:
        return None

    if len(normalized) > max_length:
        raise ValueError(
            f"{field} must not exceed {max_length} characters"
        )

    return normalized


def _required_text(
    value: str,
    field: str,
    *,
    max_length: int,
) -> str:
    normalized = _optional_text(
        value,
        field,
        max_length=max_length,
    )

    if normalized is None:
        raise ValueError(f"{field} must not be empty")

    return normalized


def canonical_json(value: Any) -> str:
    """Return compact, deterministic JSON."""
    return json.dumps(
        value,
        ensure_ascii=False,
        sort_keys=True,
        separators=(",", ":"),
    )


def validate_json_text(
    value: str | None,
    field: str,
) -> str | None:
    """Validate JSON text and return its canonical representation."""
    if value is None:
        return None

    if not isinstance(value, str):
        raise TypeError(f"{field} must be a JSON string")

    try:
        decoded = json.loads(value)
    except json.JSONDecodeError as exc:
        raise ValueError(
            f"{field} must contain valid JSON"
        ) from exc

    return canonical_json(decoded)


def validate_protected_id_hash(
    value: bytes | bytearray | memoryview | None,
) -> bytes | None:
    """Validate the protected deterministic identity hash."""
    if value is None:
        return None

    normalized = bytes(value)

    if len(normalized) != 32:
        raise ValueError(
            "protected_id_hash must contain exactly 32 bytes"
        )

    return normalized


@dataclass(frozen=True, slots=True)
class ResolvedMemberIdentity:
    """Scheme-scoped durable identity after matching has completed."""

    scheme_id: UUID | str
    employee_number: str | None = None
    protected_id_hash: bytes | None = None
    member_name: str | None = None
    date_of_birth: date | None = None
    gender_code: str | None = None

    def __post_init__(self) -> None:
        _uuid_text(self.scheme_id)

        _optional_text(
            self.employee_number,
            "employee_number",
            max_length=100,
        )
        _optional_text(
            self.member_name,
            "member_name",
            max_length=200,
        )
        _optional_text(
            self.gender_code,
            "gender_code",
            max_length=30,
        )
        validate_protected_id_hash(
            self.protected_id_hash
        )

        if (
            self.employee_number is None
            and self.protected_id_hash is None
        ):
            raise ValueError(
                "A durable identity requires employee_number "
                "or protected_id_hash"
            )


@dataclass(frozen=True, slots=True)
class RunMemberRecord:
    """Immutable source-row occurrence participating in one run quote."""

    run_quote_id: UUID | str
    source_object_id: UUID | str
    source_row_index: int
    source_role_code: str = "legacy"
    member_id: UUID | str | None = None
    raw_member_json: str | None = None
    scheme_category_id: UUID | str | None = None
    match_method_code: str | None = None
    match_confidence: float | None = None

    def __post_init__(self) -> None:
        _uuid_text(self.run_quote_id)
        _uuid_text(self.source_object_id)
        _optional_uuid_text(self.member_id)
        _optional_uuid_text(self.scheme_category_id)

        if self.source_row_index < 0:
            raise ValueError("source_row_index must be >= 0")

        _required_text(
            self.source_role_code,
            "source_role_code",
            max_length=50,
        )

        if self.match_method_code is not None:
            method = _required_text(
                self.match_method_code,
                "match_method_code",
                max_length=30,
            )

            if method not in _ALLOWED_MATCH_METHODS:
                raise ValueError(
                    f"Unsupported match_method_code: {method}"
                )

        if self.match_confidence is not None:
            if not 0 <= self.match_confidence <= 1:
                raise ValueError(
                    "match_confidence must be between 0 and 1"
                )

        validate_json_text(
            self.raw_member_json,
            "raw_member_json",
        )


@dataclass(frozen=True, slots=True)
class MemberEditRecord:
    """Append-only proposed or decided member-field correction."""

    run_member_id: int
    field_name: str
    edit_source_code: str
    edit_status_code: str
    old_value_json: str | None = None
    new_value_json: str | None = None
    rule_code: str | None = None
    model_version: str | None = None
    created_by: UUID | str | None = None
    decided_by: UUID | str | None = None

    def __post_init__(self) -> None:
        if self.run_member_id < 1:
            raise ValueError("run_member_id must be >= 1")

        _required_text(
            self.field_name,
            "field_name",
            max_length=128,
        )

        source = _required_text(
            self.edit_source_code,
            "edit_source_code",
            max_length=30,
        )

        if source not in _ALLOWED_EDIT_SOURCES:
            raise ValueError(
                f"Unsupported edit_source_code: {source}"
            )

        status = _required_text(
            self.edit_status_code,
            "edit_status_code",
            max_length=30,
        )

        if status not in _ALLOWED_EDIT_STATUSES:
            raise ValueError(
                f"Unsupported edit_status_code: {status}"
            )

        validate_json_text(
            self.old_value_json,
            "old_value_json",
        )
        validate_json_text(
            self.new_value_json,
            "new_value_json",
        )

        _optional_text(
            self.rule_code,
            "rule_code",
            max_length=100,
        )
        _optional_text(
            self.model_version,
            "model_version",
            max_length=50,
        )

        if status in {"ACCEPTED", "REJECTED", "APPLIED"}:
            if self.decided_by is None:
                raise ValueError(
                    "decided_by is required for a decided edit"
                )

        _optional_uuid_text(self.created_by)
        _optional_uuid_text(self.decided_by)


def get_or_create_member_identity(
    cursor,
    record: ResolvedMemberIdentity,
) -> str:
    """Resolve or insert a durable scheme-scoped member identity.

    Resolution priority is protected identity hash, then employee number.
    Existing identities are returned without updating durable attributes.
    Matching and maintenance remain separate responsibilities.
    """
    scheme_id = _uuid_text(record.scheme_id)
    employee_number = _optional_text(
        record.employee_number,
        "employee_number",
        max_length=100,
    )
    protected_hash = validate_protected_id_hash(
        record.protected_id_hash
    )

    if protected_hash is not None:
        row = cursor.execute(
            """
            SELECT
                member_id,
                employee_number,
                protected_id_hash
            FROM pricing.member_identity
            WHERE scheme_id = ?
              AND protected_id_hash = ?
              AND is_active = 1
            """,
            scheme_id,
            protected_hash,
        ).fetchone()

        if row is not None:
            if (
                employee_number is not None
                and row.employee_number is not None
                and row.employee_number != employee_number
            ):
                raise ValueError(
                    "protected_id_hash already belongs to a "
                    "different employee_number"
                )

            return _uuid_text(row.member_id)

    if employee_number is not None:
        row = cursor.execute(
            """
            SELECT
                member_id,
                protected_id_hash
            FROM pricing.member_identity
            WHERE scheme_id = ?
              AND employee_number = ?
              AND is_active = 1
            """,
            scheme_id,
            employee_number,
        ).fetchone()

        if row is not None:
            existing_hash = (
                None
                if row.protected_id_hash is None
                else bytes(row.protected_id_hash)
            )

            if (
                protected_hash is not None
                and existing_hash is not None
                and existing_hash != protected_hash
            ):
                raise ValueError(
                    "employee_number already belongs to a "
                    "different protected identity"
                )

            return _uuid_text(row.member_id)

    member_id = str(uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.member_identity (
            member_id,
            scheme_id,
            employee_number,
            protected_id_hash,
            member_name,
            date_of_birth,
            gender_code
        )
        VALUES (?, ?, ?, ?, ?, ?, ?)
        """,
        member_id,
        scheme_id,
        employee_number,
        protected_hash,
        _optional_text(
            record.member_name,
            "member_name",
            max_length=200,
        ),
        record.date_of_birth,
        _optional_text(
            record.gender_code,
            "gender_code",
            max_length=30,
        ),
    )

    return member_id


def add_run_member(
    cursor,
    record: RunMemberRecord,
) -> int:
    """Persist one immutable source-row occurrence."""
    row = cursor.execute(
        """
        INSERT INTO pricing.run_member (
            run_quote_id,
            member_id,
            source_object_id,
            source_role_code,
            source_row_index,
            raw_member_json,
            scheme_category_id,
            match_method_code,
            match_confidence
        )
        OUTPUT INSERTED.run_member_id
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)
        """,
        _uuid_text(record.run_quote_id),
        _optional_uuid_text(record.member_id),
        _uuid_text(record.source_object_id),
        _required_text(
            record.source_role_code,
            "source_role_code",
            max_length=50,
        ),
        record.source_row_index,
        validate_json_text(
            record.raw_member_json,
            "raw_member_json",
        ),
        _optional_uuid_text(
            record.scheme_category_id
        ),
        (
            None
            if record.match_method_code is None
            else record.match_method_code.strip()
        ),
        record.match_confidence,
    ).fetchone()

    if row is None:
        raise RuntimeError(
            "SQL Server did not return run_member_id"
        )

    return int(row.run_member_id)


def add_member_edit(
    cursor,
    record: MemberEditRecord,
) -> int:
    """Append one auditable correction without updating raw source data."""
    is_decided = record.edit_status_code in {
        "ACCEPTED",
        "REJECTED",
        "APPLIED",
    }

    row = cursor.execute(
        """
        INSERT INTO pricing.member_edit (
            run_member_id,
            field_name,
            old_value_json,
            new_value_json,
            edit_source_code,
            edit_status_code,
            rule_code,
            model_version,
            created_by,
            decided_by,
            decided_at
        )
        OUTPUT INSERTED.member_edit_id
        VALUES (
            ?, ?, ?, ?, ?, ?, ?, ?, ?, ?,
            CASE WHEN ? = 1 THEN SYSUTCDATETIME() ELSE NULL END
        )
        """,
        record.run_member_id,
        record.field_name.strip(),
        validate_json_text(
            record.old_value_json,
            "old_value_json",
        ),
        validate_json_text(
            record.new_value_json,
            "new_value_json",
        ),
        record.edit_source_code.strip(),
        record.edit_status_code.strip(),
        _optional_text(
            record.rule_code,
            "rule_code",
            max_length=100,
        ),
        _optional_text(
            record.model_version,
            "model_version",
            max_length=50,
        ),
        _optional_uuid_text(record.created_by),
        _optional_uuid_text(record.decided_by),
        1 if is_decided else 0,
    ).fetchone()

    if row is None:
        raise RuntimeError(
            "SQL Server did not return member_edit_id"
        )

    return int(row.member_edit_id)



def _prepare_run_member_row(
    input_ordinal: int,
    record: RunMemberRecord,
) -> tuple:
    """Validate and normalize one row for single or bulk persistence."""
    if input_ordinal < 0:
        raise ValueError("input_ordinal must be >= 0")

    return (
        input_ordinal,
        _uuid_text(record.run_quote_id),
        _optional_uuid_text(record.member_id),
        _uuid_text(record.source_object_id),
        _required_text(
            record.source_role_code,
            "source_role_code",
            max_length=50,
        ),
        record.source_row_index,
        validate_json_text(
            record.raw_member_json,
            "raw_member_json",
        ),
        _optional_uuid_text(record.scheme_category_id),
        (
            None
            if record.match_method_code is None
            else record.match_method_code.strip()
        ),
        record.match_confidence,
    )


def add_run_members_bulk(
    cursor,
    records: Sequence[RunMemberRecord],
    *,
    batch_size: int = 10_000,
) -> list[int]:
    """Insert run-member rows in bulk and recover IDs in input order.

    A connection-local temporary table carries an explicit input ordinal.
    MERGE with an always-false predicate provides a set-based INSERT while
    allowing OUTPUT to return both the source ordinal and generated identity.
    """
    if batch_size < 1:
        raise ValueError("batch_size must be >= 1")

    if not records:
        return []

    prepared = [
        _prepare_run_member_row(
            ordinal,
            record,
        )
        for ordinal, record in enumerate(records)
    ]

    cursor.execute(
        """
        CREATE TABLE #run_member_stage (
            input_ordinal int NOT NULL PRIMARY KEY,
            run_quote_id uniqueidentifier NOT NULL,
            member_id uniqueidentifier NULL,
            source_object_id uniqueidentifier NOT NULL,
            source_role_code nvarchar(50) NOT NULL,
            source_row_index int NOT NULL,
            raw_member_json nvarchar(max) NULL,
            scheme_category_id uniqueidentifier NULL,
            match_method_code nvarchar(30) NULL,
            match_confidence decimal(9,8) NULL
        );

        CREATE TABLE #run_member_map (
            input_ordinal int NOT NULL PRIMARY KEY,
            run_member_id bigint NOT NULL
        );
        """
    )

    insert_stage_sql = """
        INSERT INTO #run_member_stage (
            input_ordinal,
            run_quote_id,
            member_id,
            source_object_id,
            source_role_code,
            source_row_index,
            raw_member_json,
            scheme_category_id,
            match_method_code,
            match_confidence
        )
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
    """

    previous_fast = getattr(
        cursor,
        "fast_executemany",
        False,
    )

    # pyodbc fast_executemany otherwise infers string buffer
    # sizes from early rows. Real CTR raw-member JSON varies
    # materially in width across GLA/SP/FC/GIP/TIP populations.
    # Bind raw_member_json explicitly to the widest validated row.
    raw_json_max_length = max(
        (
            len(row[6])
            for row in prepared
            if row[6] is not None
        ),
        default=1,
    )

    try:
        cursor.fast_executemany = True

        cursor.setinputsizes(
            [
                None,  # input_ordinal
                None,  # run_quote_id
                None,  # member_id
                None,  # source_object_id
                (
                    pyodbc.SQL_WVARCHAR,
                    50,
                    0,
                ),  # source_role_code
                None,  # source_row_index
                (
                    pyodbc.SQL_WVARCHAR,
                    raw_json_max_length,
                    0,
                ),
                None,  # scheme_category_id
                (
                    pyodbc.SQL_WVARCHAR,
                    30,
                    0,
                ),
                None,  # match_confidence
            ]
        )

        for start in range(
            0,
            len(prepared),
            batch_size,
        ):
            cursor.executemany(
                insert_stage_sql,
                prepared[
                    start:
                    start + batch_size
                ],
            )
    finally:
        # setinputsizes() remains attached to a pyodbc cursor and can
        # corrupt a later statement with a different parameter shape.
        # Remove the temporary bulk bindings before returning control.
        cursor.setinputsizes([])
        cursor.fast_executemany = previous_fast

    cursor.execute(
        """
        MERGE pricing.run_member AS target
        USING #run_member_stage AS source
            ON 1 = 0
        WHEN NOT MATCHED THEN
            INSERT (
                run_quote_id,
                member_id,
                source_object_id,
                source_role_code,
                source_row_index,
                raw_member_json,
                scheme_category_id,
                match_method_code,
                match_confidence
            )
            VALUES (
                source.run_quote_id,
                source.member_id,
                source.source_object_id,
                source.source_role_code,
                source.source_row_index,
                source.raw_member_json,
                source.scheme_category_id,
                source.match_method_code,
                source.match_confidence
            )
        OUTPUT
            source.input_ordinal,
            INSERTED.run_member_id
        INTO #run_member_map (
            input_ordinal,
            run_member_id
        );
        """
    )

    rows = cursor.execute(
        """
        SELECT
            input_ordinal,
            run_member_id
        FROM #run_member_map
        ORDER BY input_ordinal
        """
    ).fetchall()

    if len(rows) != len(records):
        raise RuntimeError(
            "Bulk run-member identity recovery returned "
            f"{len(rows)} rows for {len(records)} inputs"
        )

    for expected, row in enumerate(rows):
        if int(row.input_ordinal) != expected:
            raise RuntimeError(
                "Bulk run-member identity recovery lost input ordering"
            )

    return [
        int(row.run_member_id)
        for row in rows
    ]
