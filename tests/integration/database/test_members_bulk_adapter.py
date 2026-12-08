from __future__ import annotations

import pytest

from BackendEngine.pricing_engine.persistence.members import (
    RunMemberRecord,
    add_run_member,
    add_run_members_bulk,
)
from BackendEngine.pricing_engine.persistence.runs import (
    create_run_quote,
)

pytestmark = pytest.mark.integration


def _record(
    run_quote_id,
    source_object_id,
    index,
):
    return RunMemberRecord(
        run_quote_id=run_quote_id,
        source_object_id=source_object_id,
        source_row_index=index,
        raw_member_json=(
            '{"annual_salary":'
            + str(100000 + index)
            + '}'
        ),
        match_method_code="NEW",
        match_confidence=0.5,
    )


def test_bulk_values_match_single_row_adapter(
    cur,
    seeded,
):
    run_quote_id = create_run_quote(
        cur,
        run_id=seeded["run"],
        quote_version_id=seeded["quote_version"],
        batch_slot=1,
    )

    single_id = add_run_member(
        cur,
        _record(
            run_quote_id,
            seeded["source_object"],
            100,
        ),
    )

    bulk_ids = add_run_members_bulk(
        cur,
        [
            _record(
                run_quote_id,
                seeded["source_object"],
                index,
            )
            for index in range(101, 106)
        ],
        batch_size=2,
    )

    assert len(bulk_ids) == 5
    assert bulk_ids == sorted(bulk_ids)
    assert len(set(bulk_ids)) == 5

    single = cur.execute(
        """
        SELECT
            raw_member_json,
            match_method_code,
            match_confidence
        FROM pricing.run_member
        WHERE run_member_id = ?
        """,
        single_id,
    ).fetchone()

    bulk = cur.execute(
        """
        SELECT
            source_row_index,
            raw_member_json,
            match_method_code,
            match_confidence
        FROM pricing.run_member
        WHERE run_member_id IN (?, ?, ?, ?, ?)
        ORDER BY source_row_index
        """,
        *bulk_ids,
    ).fetchall()

    assert len(bulk) == 5

    for offset, row in enumerate(
        bulk,
        start=101,
    ):
        assert row.source_row_index == offset
        assert row.raw_member_json == (
            '{"annual_salary":'
            + str(100000 + offset)
            + '}'
        )
        assert (
            row.match_method_code
            == single.match_method_code
        )
        assert (
            row.match_confidence
            == single.match_confidence
        )


def test_bulk_run_member_identity_mapping_follows_input_order(
    cur,
    seeded,
):
    run_quote_id = create_run_quote(
        cur,
        run_id=seeded["run"],
        quote_version_id=seeded["quote_version"],
        batch_slot=1,
    )

    indexes = [
        40,
        10,
        30,
        20,
    ]

    ids = add_run_members_bulk(
        cur,
        [
            _record(
                run_quote_id,
                seeded["source_object"],
                index,
            )
            for index in indexes
        ],
        batch_size=3,
    )

    recovered = []

    for run_member_id in ids:
        recovered.append(
            cur.execute(
                """
                SELECT source_row_index
                FROM pricing.run_member
                WHERE run_member_id = ?
                """,
                run_member_id,
            ).fetchval()
        )

    assert recovered == indexes


def test_bulk_run_member_duplicate_source_rolls_back_statement(
    cur,
    seeded,
):
    run_quote_id = create_run_quote(
        cur,
        run_id=seeded["run"],
        quote_version_id=seeded["quote_version"],
        batch_slot=1,
    )

    records = [
        _record(
            run_quote_id,
            seeded["source_object"],
            1,
        ),
        _record(
            run_quote_id,
            seeded["source_object"],
            1,
        ),
    ]

    with pytest.raises(Exception):
        add_run_members_bulk(
            cur,
            records,
        )

    assert cur.execute(
        """
        SELECT COUNT(*)
        FROM pricing.run_member
        WHERE run_quote_id = ?
        """,
        run_quote_id,
    ).fetchval() == 0


def test_bulk_run_members_handles_variable_json_widths(
    cur,
    seeded,
):
    run_quote_id = create_run_quote(
        cur,
        run_id=seeded["run"],
        quote_version_id=seeded["quote_version"],
        batch_slot=1,
    )

    payloads = [
        '{"value":"short"}',
        '{"value":"' + ("x" * 600) + '"}',
        '{"value":"' + ("y" * 1200) + '"}',
        '{"value":"' + ("z" * 900) + '"}',
    ]

    records = [
        RunMemberRecord(
            run_quote_id=run_quote_id,
            source_object_id=seeded[
                "source_object"
            ],
            source_row_index=index,
            raw_member_json=payload,
        )
        for index, payload
        in enumerate(payloads)
    ]

    ids = add_run_members_bulk(
        cur,
        records,
        batch_size=2,
    )

    assert len(ids) == len(payloads)

    rows = cur.execute(
        """
        SELECT
            source_row_index,
            raw_member_json
        FROM pricing.run_member
        WHERE run_quote_id = ?
        ORDER BY source_row_index
        """,
        run_quote_id,
    ).fetchall()

    assert [
        row.raw_member_json
        for row in rows
    ] == payloads
