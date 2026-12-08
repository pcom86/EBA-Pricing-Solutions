from __future__ import annotations

from datetime import date

import pytest

from BackendEngine.pricing_engine.persistence.members import (
    MemberEditRecord,
    ResolvedMemberIdentity,
    RunMemberRecord,
    canonical_json,
    validate_protected_id_hash,
)


UUID_1 = "00000000-0000-0000-0000-000000000001"
UUID_2 = "00000000-0000-0000-0000-000000000002"


def test_member_json_is_canonical():
    assert canonical_json(
        {
            "salary": 100000,
            "name": "Test",
        }
    ) == '{"name":"Test","salary":100000}'


@pytest.mark.parametrize(
    "value",
    [
        b"",
        b"a" * 31,
        b"a" * 33,
    ],
)
def test_protected_hash_requires_32_bytes(value):
    with pytest.raises(ValueError):
        validate_protected_id_hash(value)


def test_protected_hash_accepts_exactly_32_bytes():
    value = b"a" * 32

    assert validate_protected_id_hash(value) == value


def test_identity_requires_stable_identifier():
    with pytest.raises(ValueError):
        ResolvedMemberIdentity(
            scheme_id=UUID_1,
            member_name="No Stable Identifier",
        )


def test_identity_accepts_employee_number():
    record = ResolvedMemberIdentity(
        scheme_id=UUID_1,
        employee_number="EMP-1",
        member_name="Test Member",
        date_of_birth=date(1990, 1, 1),
    )

    assert record.employee_number == "EMP-1"


@pytest.mark.parametrize("row_index", [-1, -100])
def test_run_member_rejects_negative_source_row(row_index):
    with pytest.raises(ValueError):
        RunMemberRecord(
            run_quote_id=UUID_1,
            source_object_id=UUID_2,
            source_row_index=row_index,
        )


@pytest.mark.parametrize(
    "confidence",
    [-0.01, 1.01, 100],
)
def test_run_member_rejects_invalid_confidence(confidence):
    with pytest.raises(ValueError):
        RunMemberRecord(
            run_quote_id=UUID_1,
            source_object_id=UUID_2,
            source_row_index=0,
            match_confidence=confidence,
        )


def test_run_member_rejects_unknown_match_method():
    with pytest.raises(ValueError):
        RunMemberRecord(
            run_quote_id=UUID_1,
            source_object_id=UUID_2,
            source_row_index=0,
            match_method_code="MAGIC",
        )


def test_run_member_rejects_malformed_raw_json():
    with pytest.raises(ValueError):
        RunMemberRecord(
            run_quote_id=UUID_1,
            source_object_id=UUID_2,
            source_row_index=0,
            raw_member_json="{bad",
        )


def test_decided_edit_requires_decider():
    with pytest.raises(ValueError):
        MemberEditRecord(
            run_member_id=1,
            field_name="annual_salary",
            edit_source_code="MANUAL",
            edit_status_code="ACCEPTED",
            old_value_json="100000",
            new_value_json='{"value":110000}',
        )


def test_proposed_edit_does_not_require_decider():
    record = MemberEditRecord(
        run_member_id=1,
        field_name="annual_salary",
        edit_source_code="RULE",
        edit_status_code="PROPOSED",
        old_value_json="100000",
        new_value_json='{"value":110000}',
    )

    assert record.decided_by is None


def test_member_edit_rejects_malformed_json():
    with pytest.raises(ValueError):
        MemberEditRecord(
            run_member_id=1,
            field_name="annual_salary",
            edit_source_code="RULE",
            edit_status_code="PROPOSED",
            old_value_json="{bad",
            new_value_json='{"value":110000}',
        )



def test_run_member_rejects_empty_source_role():
    with pytest.raises(
        ValueError,
        match="source_role_code must not be empty",
    ):
        RunMemberRecord(
            run_quote_id=UUID_1,
            source_object_id=UUID_2,
            source_row_index=0,
            source_role_code="  ",
        )


def test_run_member_rejects_oversized_source_role():
    with pytest.raises(
        ValueError,
        match="source_role_code must not exceed 50 characters",
    ):
        RunMemberRecord(
            run_quote_id=UUID_1,
            source_object_id=UUID_2,
            source_row_index=0,
            source_role_code="x" * 51,
        )


def test_run_member_defaults_legacy_role():
    record = RunMemberRecord(
        run_quote_id=UUID_1,
        source_object_id=UUID_2,
        source_row_index=0,
    )

    assert record.source_role_code == "legacy"
