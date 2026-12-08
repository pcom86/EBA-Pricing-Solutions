from __future__ import annotations

import pytest

from BackendEngine.pricing_engine.persistence.members import (
    RunMemberRecord,
    add_run_members_bulk,
)


UUID_1 = "00000000-0000-0000-0000-000000000001"
UUID_2 = "00000000-0000-0000-0000-000000000002"


class NoSQLCursor:
    def execute(self, *args, **kwargs):
        raise AssertionError(
            "SQL must not execute when validation fails"
        )


def _record(index: int):
    return RunMemberRecord(
        run_quote_id=UUID_1,
        source_object_id=UUID_2,
        source_row_index=index,
        raw_member_json=(
            '{"annual_salary":100000}'
        ),
        match_method_code="NEW",
        match_confidence=0.5,
    )


def test_bulk_run_members_accepts_empty_input():
    assert add_run_members_bulk(
        NoSQLCursor(),
        [],
    ) == []


def test_bulk_run_members_rejects_invalid_batch_size():
    with pytest.raises(ValueError):
        add_run_members_bulk(
            NoSQLCursor(),
            [_record(1)],
            batch_size=0,
        )


def test_bulk_run_members_validates_all_rows_before_sql():
    records = [
        _record(1),
        RunMemberRecord(
            run_quote_id=UUID_1,
            source_object_id=UUID_2,
            source_row_index=2,
            raw_member_json='{"valid":true}',
        ),
    ]

    # Both valid records reach SQL, which this cursor deliberately rejects.
    with pytest.raises(AssertionError):
        add_run_members_bulk(
            NoSQLCursor(),
            records,
        )
