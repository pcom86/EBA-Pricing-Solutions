from __future__ import annotations

from decimal import Decimal
import uuid

import pyodbc
import pytest

from BackendEngine.pricing_engine.persistence.results import (
    AggregatePricingResult,
    MemberPricingResult,
    add_aggregate_pricing_result,
    add_member_pricing_result,
)
from BackendEngine.pricing_engine.persistence.runs import (
    create_run_quote,
)

pytestmark = pytest.mark.integration


def _build_result_dependencies(cur, seeded):
    run_quote_id = create_run_quote(
        cur,
        run_id=seeded["run"],
        quote_version_id=seeded["quote_version"],
        batch_slot=1,
    )

    family_code = f"F-{uuid.uuid4().hex[:20]}"
    product_code = f"P-{uuid.uuid4().hex[:20]}"

    family_id = cur.execute(
        """
        INSERT INTO pricing.product_family (
            code,
            display_name
        )
        OUTPUT INSERTED.product_family_id
        VALUES (?, ?)
        """,
        family_code,
        "Results Family",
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
        VALUES (?, ?, ?, ?)
        """,
        product_code,
        "Results Product",
        family_id,
        f"E-{uuid.uuid4().hex[:32]}",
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
        VALUES (?, ?, ?, ?, ?, ?)
        """,
        quote_product_id,
        seeded["quote_version"],
        product_id,
        '{"basis":"test"}',
        "1.0",
        "a" * 64,
    )

    scheme_category_id = str(uuid.uuid4())

    cur.execute(
        """
        INSERT INTO pricing.scheme_category (
            scheme_category_id,
            quote_version_id,
            category_number,
            category_name,
            category_flag
        )
        VALUES (?, ?, 1, 'Main Members', '1001')
        """,
        scheme_category_id,
        seeded["quote_version"],
    )

    category_config_id = str(uuid.uuid4())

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
        VALUES (?, ?, ?, ?, ?, ?)
        """,
        category_config_id,
        quote_product_id,
        scheme_category_id,
        '{"benefit_multiple":3}',
        "1.0",
        "b" * 64,
    )

    member_id = str(uuid.uuid4())

    cur.execute(
        """
        INSERT INTO pricing.member_identity (
            member_id,
            scheme_id,
            employee_number
        )
        VALUES (?, ?, ?)
        """,
        member_id,
        seeded["scheme"],
        f"EMP-{uuid.uuid4().hex[:12]}",
    )

    run_member_id = cur.execute(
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
        VALUES (?, ?, ?, 'test_fixture', 1, ?, ?, 'EXACT_EMPLOYEE', 1.0)
        """,
        run_quote_id,
        member_id,
        seeded["source_object"],
        '{"annual_salary":100000.0}',
        scheme_category_id,
    ).fetchval()

    return {
        "run_quote_id": run_quote_id,
        "quote_product_id": quote_product_id,
        "category_config_id": category_config_id,
        "run_member_id": int(run_member_id),
        "member_id": member_id,
    }


def test_member_and_aggregate_results_round_trip_precisely(
    cur,
    seeded,
):
    dep = _build_result_dependencies(cur, seeded)

    member_result_id = add_member_pricing_result(
        cur,
        MemberPricingResult(
            run_quote_id=dep["run_quote_id"],
            run_member_id=dep["run_member_id"],
            quote_product_id=dep["quote_product_id"],
            category_config_id=dep[
                "category_config_id"
            ],
            rate_basic="0.12345678905",
            pre_tax_cover="1000000.55555",
            total_cover=1000000.55555,
            technical_premium="1234.56785",
            co_premium=Decimal("12.34565"),
            waiver_premium="1.23445",
            prb_premium="2.34555",
            qx="0.00012345675",
            profit_margin_amount="99.99995",
            total_annual_premium="1350.12345",
            reporting_incidence="0.00123456785",
            result_json=(
                '{"status":"priced","warnings":[]}'
            ),
        ),
    )

    aggregate_result_id = add_aggregate_pricing_result(
        cur,
        AggregatePricingResult(
            run_quote_id=dep["run_quote_id"],
            quote_product_id=dep[
                "quote_product_id"
            ],
            category_config_id=dep[
                "category_config_id"
            ],
            quote_context_code="TECHNICAL",
            gross_premium="1500.55555",
            net_premium="1400.44445",
            admin_fees="50.55555",
            profit_fees="25.44445",
            co_premium="12.34565",
            ctc_premium="3.45675",
            pro_premium="4.56785",
            average_age="42.12345",
            number_of_members=1,
            gender_split_json=(
                '{"unknown":1}'
            ),
            total_salary="100000.99995",
            total_cover="1000000.55555",
            incidence_tech="0.00123456785",
            acaf_tech="1.12345678905",
            annuity_tech="12.123456785",
            config_hash="b" * 64,
        ),
    )

    member = cur.execute(
        """
        SELECT
            member_pricing_result_id,
            rate_basic,
            pre_tax_cover,
            total_cover,
            technical_premium,
            co_premium,
            waiver_premium,
            prb_premium,
            qx,
            profit_margin_amount,
            total_annual_premium,
            reporting_incidence,
            result_json
        FROM pricing.member_pricing_result
        WHERE member_pricing_result_id = ?
        """,
        member_result_id,
    ).fetchone()

    assert member is not None
    assert member.rate_basic == Decimal("0.1234567891")
    assert member.pre_tax_cover == Decimal("1000000.5556")
    assert member.total_cover == Decimal("1000000.5556")
    assert (
        member.technical_premium
        == Decimal("1234.5679")
    )
    assert member.co_premium == Decimal("12.3457")
    assert member.waiver_premium == Decimal("1.2345")
    assert member.prb_premium == Decimal("2.3456")
    assert member.qx == Decimal("0.0001234568")
    assert (
        member.profit_margin_amount
        == Decimal("100.0000")
    )
    assert (
        member.total_annual_premium
        == Decimal("1350.1235")
    )
    assert (
        member.reporting_incidence
        == Decimal("0.0012345679")
    )
    assert member.result_json == (
        '{"status":"priced","warnings":[]}'
    )

    aggregate = cur.execute(
        """
        SELECT
            pricing_result_id,
            gross_premium,
            net_premium,
            admin_fees,
            profit_fees,
            co_premium,
            ctc_premium,
            pro_premium,
            average_age,
            number_of_members,
            gender_split_json,
            total_salary,
            total_cover,
            incidence_tech,
            acaf_tech,
            annuity_tech,
            config_hash
        FROM pricing.pricing_result
        WHERE pricing_result_id = ?
        """,
        aggregate_result_id,
    ).fetchone()

    assert aggregate is not None
    assert aggregate.gross_premium == Decimal("1500.5556")
    assert aggregate.net_premium == Decimal("1400.4445")
    assert aggregate.admin_fees == Decimal("50.5556")
    assert aggregate.profit_fees == Decimal("25.4445")
    assert aggregate.co_premium == Decimal("12.3457")
    assert aggregate.ctc_premium == Decimal("3.4568")
    assert aggregate.pro_premium == Decimal("4.5679")
    assert aggregate.average_age == Decimal("42.1235")
    assert aggregate.number_of_members == 1
    assert aggregate.gender_split_json == '{"unknown":1}'
    assert aggregate.total_salary == Decimal("100001.0000")
    assert aggregate.total_cover == Decimal("1000000.5556")
    assert aggregate.incidence_tech == Decimal("0.0012345679")
    assert aggregate.acaf_tech == Decimal("1.1234567891")
    assert aggregate.annuity_tech == Decimal("12.12345679")
    assert aggregate.config_hash == "b" * 64

    # Root entities remain unchanged by result persistence.
    member_identity = cur.execute(
        """
        SELECT employee_number
        FROM pricing.member_identity
        WHERE member_id = ?
        """,
        dep["member_id"],
    ).fetchone()

    quote_product = cur.execute(
        """
        SELECT config_json, config_hash
        FROM pricing.quote_product
        WHERE quote_product_id = ?
        """,
        dep["quote_product_id"],
    ).fetchone()

    assert member_identity.employee_number.startswith(
        "EMP-"
    )
    assert quote_product.config_json == '{"basis":"test"}'
    assert quote_product.config_hash == "a" * 64


def test_duplicate_result_grains_are_rejected(
    cur,
    seeded,
):
    dep = _build_result_dependencies(cur, seeded)

    member_record = MemberPricingResult(
        run_quote_id=dep["run_quote_id"],
        run_member_id=dep["run_member_id"],
        quote_product_id=dep["quote_product_id"],
        category_config_id=dep[
            "category_config_id"
        ],
        technical_premium="100.00",
    )

    add_member_pricing_result(
        cur,
        member_record,
    )

    cur.execute("SAVE TRANSACTION duplicate_member_result")

    try:
        add_member_pricing_result(
            cur,
            member_record,
        )
    except pyodbc.IntegrityError:
        cur.execute(
            "ROLLBACK TRANSACTION duplicate_member_result"
        )
    else:
        raise AssertionError(
            "Duplicate member result grain was accepted"
        )

    aggregate_record = AggregatePricingResult(
        run_quote_id=dep["run_quote_id"],
        quote_product_id=dep["quote_product_id"],
        category_config_id=dep[
            "category_config_id"
        ],
        quote_context_code="TECHNICAL",
        number_of_members=1,
        total_cover="1000000",
        config_hash="b" * 64,
    )

    add_aggregate_pricing_result(
        cur,
        aggregate_record,
    )

    cur.execute(
        "SAVE TRANSACTION duplicate_aggregate_result"
    )

    try:
        add_aggregate_pricing_result(
            cur,
            aggregate_record,
        )
    except pyodbc.IntegrityError:
        cur.execute(
            "ROLLBACK TRANSACTION "
            "duplicate_aggregate_result"
        )
    else:
        raise AssertionError(
            "Duplicate aggregate result grain was accepted"
        )


def test_null_category_aggregate_is_supported(
    cur,
    seeded,
):
    dep = _build_result_dependencies(cur, seeded)

    result_id = add_aggregate_pricing_result(
        cur,
        AggregatePricingResult(
            run_quote_id=dep["run_quote_id"],
            quote_product_id=dep[
                "quote_product_id"
            ],
            category_config_id=None,
            quote_context_code="TECHNICAL",
            number_of_members=1,
            total_cover="1000.00",
            config_hash="b" * 64,
        ),
    )

    row = cur.execute(
        """
        SELECT category_config_id, total_cover
        FROM pricing.pricing_result
        WHERE pricing_result_id = ?
        """,
        result_id,
    ).fetchone()

    assert row.category_config_id is None
    assert row.total_cover == Decimal("1000.0000")
