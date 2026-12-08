from __future__ import annotations

from datetime import date
import hashlib
from uuid import UUID
import uuid

import pyodbc
import pytest

from BackendEngine.pricing_engine.persistence.members import (
    MemberEditRecord,
    ResolvedMemberIdentity,
    RunMemberRecord,
    add_member_edit,
    add_run_member,
    get_or_create_member_identity,
)
from BackendEngine.pricing_engine.persistence.runs import (
    create_run_quote,
)

pytestmark = pytest.mark.integration


def _new_quote_version(
    cur,
    seeded,
    *,
    version_number: int,
) -> str:
    quote_version_id = str(uuid.uuid4())

    cur.execute(
        """
        INSERT INTO pricing.quote_version (
            quote_version_id,
            quote_id,
            version_number,
            calculation_date,
            quote_context_code,
            status_code,
            config_schema_version,
            config_hash,
            created_by
        )
        VALUES (
            ?,
            ?,
            ?,
            CAST(GETUTCDATE() AS date),
            'TECHNICAL',
            'VALIDATED',
            '1.0',
            ?,
            ?
        )
        """,
        quote_version_id,
        seeded["quote"],
        version_number,
        f"{version_number:064x}",
        seeded["staff"],
    )

    return quote_version_id


def test_member_lineage_and_edits_are_append_only(
    cur,
    seeded,
):
    employee_number = f"EMP-{uuid.uuid4().hex[:12]}"
    protected_hash = hashlib.sha256(
        employee_number.encode("utf-8")
    ).digest()

    identity = ResolvedMemberIdentity(
        scheme_id=seeded["scheme"],
        employee_number=employee_number,
        protected_id_hash=protected_hash,
        member_name="Member Lineage Test",
        date_of_birth=date(1985, 5, 20),
        gender_code="UNKNOWN",
    )

    member_id_1 = get_or_create_member_identity(
        cur,
        identity,
    )

    member_id_2 = get_or_create_member_identity(
        cur,
        identity,
    )

    assert UUID(member_id_1) == UUID(member_id_2)

    identities = cur.execute(
        """
        SELECT COUNT(*)
        FROM pricing.member_identity
        WHERE scheme_id = ?
          AND employee_number = ?
        """,
        seeded["scheme"],
        employee_number,
    ).fetchval()

    assert identities == 1

    # --------------------------------------------------------------
    # Same durable member appears in two independent run quotes.
    # --------------------------------------------------------------

    run_quote_1 = create_run_quote(
        cur,
        run_id=seeded["run"],
        quote_version_id=seeded["quote_version"],
        batch_slot=1,
    )

    quote_version_2 = _new_quote_version(
        cur,
        seeded,
        version_number=2,
    )

    run_quote_2 = create_run_quote(
        cur,
        run_id=seeded["run"],
        quote_version_id=quote_version_2,
        batch_slot=2,
    )

    raw_json_1 = (
        '{"annual_salary":100000.0,'
        '"employee_number":"'
        + employee_number
        + '","source":"member_sheet"}'
    )

    raw_json_2 = (
        '{"annual_salary":110000.0,'
        '"employee_number":"'
        + employee_number
        + '","source":"member_sheet"}'
    )

    run_member_1 = add_run_member(
        cur,
        RunMemberRecord(
            run_quote_id=run_quote_1,
            member_id=member_id_1,
            source_object_id=seeded["source_object"],
            source_row_index=10,
            raw_member_json=raw_json_1,
            match_method_code="EXACT_EMPLOYEE",
            match_confidence=1.0,
        ),
    )

    run_member_2 = add_run_member(
        cur,
        RunMemberRecord(
            run_quote_id=run_quote_2,
            member_id=member_id_1,
            source_object_id=seeded["source_object"],
            source_row_index=10,
            raw_member_json=raw_json_2,
            match_method_code="EXACT_EMPLOYEE",
            match_confidence=1.0,
        ),
    )

    assert run_member_1 != run_member_2

    occurrences = cur.execute(
        """
        SELECT
            run_member_id,
            run_quote_id,
            member_id,
            source_object_id,
            source_row_index,
            raw_member_json,
            match_method_code,
            match_confidence
        FROM pricing.run_member
        WHERE run_member_id IN (?, ?)
        ORDER BY run_member_id
        """,
        run_member_1,
        run_member_2,
    ).fetchall()

    assert len(occurrences) == 2

    assert UUID(str(occurrences[0].member_id)) == UUID(
        member_id_1
    )
    assert UUID(str(occurrences[1].member_id)) == UUID(
        member_id_1
    )

    assert (
        UUID(str(occurrences[0].run_quote_id))
        != UUID(str(occurrences[1].run_quote_id))
    )

    assert occurrences[0].source_row_index == 10
    assert occurrences[1].source_row_index == 10

    assert occurrences[0].raw_member_json == raw_json_1
    assert occurrences[1].raw_member_json == raw_json_2

    assert (
        occurrences[0].match_method_code
        == "EXACT_EMPLOYEE"
    )
    assert float(occurrences[0].match_confidence) == 1.0

    # --------------------------------------------------------------
    # Duplicate source lineage inside one run quote is rejected.
    # --------------------------------------------------------------

    cur.execute("SAVE TRANSACTION duplicate_lineage_probe")

    try:
        add_run_member(
            cur,
            RunMemberRecord(
                run_quote_id=run_quote_1,
                member_id=member_id_1,
                source_object_id=seeded["source_object"],
                source_row_index=10,
                raw_member_json=raw_json_1,
                match_method_code="EXACT_EMPLOYEE",
                match_confidence=1.0,
            ),
        )
    except pyodbc.IntegrityError:
        cur.execute(
            "ROLLBACK TRANSACTION duplicate_lineage_probe"
        )
    else:
        raise AssertionError(
            "Duplicate source lineage was accepted"
        )

    # --------------------------------------------------------------
    # Edits append audit records and do not rewrite raw input.
    # --------------------------------------------------------------

    proposed_edit_id = add_member_edit(
        cur,
        MemberEditRecord(
            run_member_id=run_member_1,
            field_name="annual_salary",
            edit_source_code="RULE",
            edit_status_code="PROPOSED",
            old_value_json='{"value":100000.0}',
            new_value_json='{"value":105000.0}',
            rule_code="SALARY_REVIEW",
            model_version="rules-1.0",
            created_by=seeded["staff"],
        ),
    )

    accepted_edit_id = add_member_edit(
        cur,
        MemberEditRecord(
            run_member_id=run_member_1,
            field_name="annual_salary",
            edit_source_code="MANUAL",
            edit_status_code="ACCEPTED",
            old_value_json='{"value":100000.0}',
            new_value_json='{"value":105000.0}',
            created_by=seeded["staff"],
            decided_by=seeded["staff"],
        ),
    )

    assert proposed_edit_id != accepted_edit_id

    edits = cur.execute(
        """
        SELECT
            member_edit_id,
            edit_source_code,
            edit_status_code,
            old_value_json,
            new_value_json,
            decided_by,
            decided_at
        FROM pricing.member_edit
        WHERE run_member_id = ?
        ORDER BY member_edit_id
        """,
        run_member_1,
    ).fetchall()

    assert len(edits) == 2

    assert edits[0].edit_source_code == "RULE"
    assert edits[0].edit_status_code == "PROPOSED"
    assert edits[0].decided_by is None
    assert edits[0].decided_at is None

    assert edits[1].edit_source_code == "MANUAL"
    assert edits[1].edit_status_code == "ACCEPTED"
    assert UUID(str(edits[1].decided_by)) == UUID(
        seeded["staff"]
    )
    assert edits[1].decided_at is not None

    raw_after_edits = cur.execute(
        """
        SELECT raw_member_json
        FROM pricing.run_member
        WHERE run_member_id = ?
        """,
        run_member_1,
    ).fetchval()

    assert raw_after_edits == raw_json_1

    # Salary stays in the run occurrence, not durable identity.
    identity_columns = {
        row.column_name
        for row in cur.execute(
            """
            SELECT c.name AS column_name
            FROM sys.columns c
            WHERE c.object_id = OBJECT_ID(
                N'pricing.member_identity'
            )
            """
        ).fetchall()
    }

    assert "annual_salary" not in identity_columns
    assert "raw_member_json" not in identity_columns

    # The durable identity itself remains unchanged.
    durable_identity = cur.execute(
        """
        SELECT
            employee_number,
            member_name,
            date_of_birth,
            gender_code
        FROM pricing.member_identity
        WHERE member_id = ?
        """,
        member_id_1,
    ).fetchone()

    assert durable_identity.employee_number == employee_number
    assert durable_identity.member_name == "Member Lineage Test"
    assert durable_identity.date_of_birth == date(1985, 5, 20)
    assert durable_identity.gender_code == "UNKNOWN"


def test_member_identity_is_scheme_scoped(
    cur,
    seeded,
):
    employee_number = f"EMP-{uuid.uuid4().hex[:12]}"
    identity_hash = hashlib.sha256(
        employee_number.encode("utf-8")
    ).digest()

    first = get_or_create_member_identity(
        cur,
        ResolvedMemberIdentity(
            scheme_id=seeded["scheme"],
            employee_number=employee_number,
            protected_id_hash=identity_hash,
        ),
    )

    second_scheme_id = str(uuid.uuid4())

    cur.execute(
        """
        INSERT INTO pricing.scheme (
            scheme_id,
            case_id,
            scheme_business_key,
            scheme_name,
            created_by
        )
        VALUES (?, ?, ?, ?, ?)
        """,
        second_scheme_id,
        seeded["case"],
        f"SECOND-{uuid.uuid4().hex[:12]}",
        "Second Scheme",
        seeded["staff"],
    )

    second = get_or_create_member_identity(
        cur,
        ResolvedMemberIdentity(
            scheme_id=second_scheme_id,
            employee_number=employee_number,
            protected_id_hash=identity_hash,
        ),
    )

    assert UUID(first) != UUID(second)
