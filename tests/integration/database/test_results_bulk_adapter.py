from __future__ import annotations

from decimal import Decimal
import uuid

import pytest

from BackendEngine.pricing_engine.persistence.ext_fc import (
    ExtFCRateResult,
    add_ext_fc_rate_result,
)
from BackendEngine.pricing_engine.persistence.members import (
    RunMemberRecord,
    add_run_members_bulk,
)
from BackendEngine.pricing_engine.persistence.results import (
    MemberPricingResult,
    add_member_pricing_result,
    add_member_pricing_results_bulk,
)
from BackendEngine.pricing_engine.persistence.runs import (
    create_run_quote,
)

pytestmark = pytest.mark.integration


def _dependencies(cur, seeded, count):
    run_quote_id = create_run_quote(
        cur,
        run_id=seeded["run"],
        quote_version_id=seeded["quote_version"],
        batch_slot=1,
    )

    family_id = cur.execute(
        """
        INSERT INTO pricing.product_family (
            code,
            display_name
        )
        OUTPUT INSERTED.product_family_id
        VALUES (?, 'Bulk Result Family')
        """,
        f"BR-{uuid.uuid4().hex[:18]}",
    ).fetchval()

    product_id = cur.execute(
        """
        INSERT INTO pricing.product (
            code,
            display_name,
            product_family_id,
            engine_product_code
        )
        OUTPUT INSERTED.product_id
        VALUES (?, 'Bulk Result Product', ?, ?)
        """,
        f"BP-{uuid.uuid4().hex[:18]}",
        family_id,
        f"BE-{uuid.uuid4().hex[:30]}",
    ).fetchval()

    quote_product_id = str(uuid.uuid4())

    cur.execute(
        """
        INSERT INTO pricing.quote_product (
            quote_product_id,
            quote_version_id,
            product_id,
            config_json,
            config_schema_version,
            config_hash
        )
        VALUES (?, ?, ?, '{}', '1.0', ?)
        """,
        quote_product_id,
        seeded["quote_version"],
        product_id,
        "a" * 64,
    )

    run_member_ids = add_run_members_bulk(
        cur,
        [
            RunMemberRecord(
                run_quote_id=run_quote_id,
                source_object_id=seeded[
                    "source_object"
                ],
                source_row_index=index,
            )
            for index in range(count)
        ],
        batch_size=2,
    )

    return (
        run_quote_id,
        quote_product_id,
        run_member_ids,
    )


def _result(
    run_quote_id,
    quote_product_id,
    run_member_id,
    value,
):
    return MemberPricingResult(
        run_quote_id=run_quote_id,
        run_member_id=run_member_id,
        quote_product_id=quote_product_id,
        rate_basic=value / 1000,
        total_cover=(
            Decimal("1000000")
            + Decimal(str(value))
        ),
        technical_premium=(
            Decimal("123.45675")
            + Decimal(str(value))
        ),
        total_annual_premium=(
            Decimal("150.55555")
            + Decimal(str(value))
        ),
        result_json='{"status":"priced"}',
    )


def test_bulk_member_results_match_single_row_precision(
    cur,
    seeded,
):
    (
        run_quote_id,
        quote_product_id,
        member_ids,
    ) = _dependencies(
        cur,
        seeded,
        6,
    )

    single = _result(
        run_quote_id,
        quote_product_id,
        member_ids[0],
        1,
    )

    add_member_pricing_result(
        cur,
        single,
    )

    bulk_records = [
        _result(
            run_quote_id,
            quote_product_id,
            member_ids[index],
            index + 1,
        )
        for index in range(1, 6)
    ]

    inserted = add_member_pricing_results_bulk(
        cur,
        bulk_records,
        batch_size=2,
    )

    assert inserted == 5

    rows = cur.execute(
        """
        SELECT
            run_member_id,
            rate_basic,
            total_cover,
            technical_premium,
            total_annual_premium,
            result_json
        FROM pricing.member_pricing_result
        WHERE run_quote_id = ?
        ORDER BY run_member_id
        """,
        run_quote_id,
    ).fetchall()

    assert len(rows) == 6

    assert rows[0].technical_premium == Decimal(
        "124.4568"
    )

    assert rows[-1].technical_premium == Decimal(
        "129.4568"
    )

    assert rows[-1].total_annual_premium == Decimal(
        "156.5556"
    )

    assert rows[-1].result_json == (
        '{"status":"priced"}'
    )


def test_bulk_member_results_duplicate_grain_raises(
    cur,
    seeded,
):
    (
        run_quote_id,
        quote_product_id,
        member_ids,
    ) = _dependencies(
        cur,
        seeded,
        2,
    )

    duplicate = _result(
        run_quote_id,
        quote_product_id,
        member_ids[0],
        1,
    )

    records = [
        duplicate,
        duplicate,
    ]

    # pyodbc fast_executemany is not treated as a statement-level
    # transaction boundary. The adapter guarantees validation and
    # propagates SQL errors; atomicity belongs to the enclosing
    # persistence-service transaction.
    with pytest.raises(Exception):
        add_member_pricing_results_bulk(
            cur,
            records,
            batch_size=10,
        )
def test_bulk_member_results_handle_heterogeneous_decimal_and_json_widths(
    cur,
    seeded,
):
    (
        run_quote_id,
        quote_product_id,
        member_ids,
    ) = _dependencies(
        cur,
        seeded,
        5,
    )

    records = [
        MemberPricingResult(
            run_quote_id=run_quote_id,
            run_member_id=member_ids[0],
            quote_product_id=quote_product_id,
            rate_basic=None,
            total_cover=None,
            technical_premium=None,
            total_annual_premium=None,
            result_json='{"status":"inactive"}',
        ),
        MemberPricingResult(
            run_quote_id=run_quote_id,
            run_member_id=member_ids[1],
            quote_product_id=quote_product_id,
            rate_basic="0.0000000001",
            total_cover="0.0001",
            technical_premium="0.0001",
            total_annual_premium="0.0001",
            result_json='{"status":"small"}',
        ),
        MemberPricingResult(
            run_quote_id=run_quote_id,
            run_member_id=member_ids[2],
            quote_product_id=quote_product_id,
            rate_basic="12345678.1234567890",
            total_cover="999999999999999.9999",
            technical_premium="999999999999999.9999",
            total_annual_premium="999999999999999.9999",
            reporting_incidence="0.1234567890",
            result_json=(
                '{"details":"'
                + ("x" * 1200)
                + '"}'
            ),
        ),
        MemberPricingResult(
            run_quote_id=run_quote_id,
            run_member_id=member_ids[3],
            quote_product_id=quote_product_id,
            rate_basic="-0.1234567890",
            total_cover="1000000.5555",
            technical_premium="123.4568",
            total_annual_premium="150.5556",
            qx="0.0000000001",
            result_json='{"status":"normal"}',
        ),
        MemberPricingResult(
            run_quote_id=run_quote_id,
            run_member_id=member_ids[4],
            quote_product_id=quote_product_id,
            rate_basic="1.0000000000",
            total_cover="3022894.3392",
            technical_premium="12438.2061",
            total_annual_premium="12438.2061",
            reporting_incidence="32.3724753621",
            result_json=(
                '{"details":"'
                + ("y" * 700)
                + '"}'
            ),
        ),
    ]

    inserted = add_member_pricing_results_bulk(
        cur,
        records,
        batch_size=2,
    )

    assert inserted == 5

    rows = cur.execute(
        """
        SELECT
            run_member_id,
            rate_basic,
            total_cover,
            technical_premium,
            total_annual_premium,
            reporting_incidence,
            result_json
        FROM pricing.member_pricing_result
        WHERE run_quote_id = ?
        ORDER BY run_member_id
        """,
        run_quote_id,
    ).fetchall()

    assert len(rows) == 5

    assert rows[0].rate_basic is None
    assert rows[0].total_cover is None

    assert rows[1].rate_basic == Decimal(
        "0.0000000001"
    )
    assert rows[1].total_cover == Decimal(
        "0.0001"
    )

    assert rows[2].rate_basic == Decimal(
        "12345678.1234567890"
    )
    assert rows[2].total_cover == Decimal(
        "999999999999999.9999"
    )
    assert len(rows[2].result_json) > 1200

    assert rows[4].reporting_incidence == Decimal(
        "32.3724753621"
    )
    assert len(rows[4].result_json) > 700

def test_bulk_result_bindings_do_not_leak_into_following_statement(
    cur,
    seeded,
):
    (
        run_quote_id,
        quote_product_id,
        member_ids,
    ) = _dependencies(
        cur,
        seeded,
        2,
    )

    add_member_pricing_results_bulk(
        cur,
        [
            _result(
                run_quote_id,
                quote_product_id,
                member_ids[index],
                index + 1,
            )
            for index in range(2)
        ],
    )

    scheme_category_id = str(
        uuid.uuid4()
    )

    cur.execute(
        """
        INSERT INTO pricing.scheme_category (
            scheme_category_id,
            quote_version_id,
            category_number,
            category_name
        )
        VALUES (?, ?, 1, 'Ext-FC Category 1')
        """,
        scheme_category_id,
        seeded["quote_version"],
    )

    category_config_id = str(
        uuid.uuid4()
    )

    cur.execute(
        """
        INSERT INTO pricing.category_config (
            category_config_id,
            quote_product_id,
            scheme_category_id,
            config_json,
            config_schema_version,
            config_hash
        )
        VALUES (?, ?, ?, '{}', '1.0', ?)
        """,
        category_config_id,
        quote_product_id,
        scheme_category_id,
        "e" * 64,
    )

    ext_fc_id = add_ext_fc_rate_result(
        cur,
        ExtFCRateResult(
            run_quote_id=run_quote_id,
            quote_product_id=quote_product_id,
            category_config_id=(
                category_config_id
            ),
            relative_type="parents",
            band_index=0,
            start_age=0,
            end_age=21,
            cover=10000,
            risk_premium_per_life_pm=(
                "11.44792020"
            ),
        ),
    )

    assert isinstance(ext_fc_id, int)

    assert cur.execute(
        """
        SELECT COUNT(*)
        FROM pricing.ext_fc_rate_result
        WHERE ext_fc_rate_result_id = ?
        """,
        ext_fc_id,
    ).fetchval() == 1
