from __future__ import annotations

from decimal import Decimal
import uuid

import pyodbc
import pytest

from BackendEngine.pricing_engine.persistence.ext_fc import (
    ExtFCRateResult,
    add_ext_fc_rate_result,
)
from BackendEngine.pricing_engine.persistence.runs import (
    create_run_quote,
)

pytestmark = pytest.mark.integration


def _dependencies(cur, seeded):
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
        VALUES (?, 'Ext-FC Family')
        """,
        f"F-{uuid.uuid4().hex[:20]}",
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
        VALUES (?, 'Extended Family Cover', ?, ?)
        """,
        f"P-{uuid.uuid4().hex[:20]}",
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
        VALUES (?, ?, ?, '{}', '1.0', ?)
        """,
        quote_product_id,
        seeded["quote_version"],
        product_id,
        "e" * 64,
    )

    category_ids = {}

    for category in range(1, 7):
        scheme_category_id = str(uuid.uuid4())

        cur.execute(
            """
            INSERT INTO pricing.scheme_category (
                scheme_category_id,
                quote_version_id,
                category_number,
                category_name
            )
            VALUES (?, ?, ?, ?)
            """,
            scheme_category_id,
            seeded["quote_version"],
            category,
            f"Category {category}",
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
            VALUES (?, ?, ?, '{}', '1.0', ?)
            """,
            category_config_id,
            quote_product_id,
            scheme_category_id,
            "f" * 64,
        )

        category_ids[category] = (
            category_config_id
        )

    return (
        run_quote_id,
        quote_product_id,
        category_ids,
    )


def _record(
    run_quote_id,
    quote_product_id,
    category_config_id,
    *,
    relative_type="Parent",
    band_index=1,
):
    return ExtFCRateResult(
        run_quote_id=run_quote_id,
        quote_product_id=quote_product_id,
        category_config_id=category_config_id,
        relative_type=relative_type,
        band_index=band_index,
        start_age="40.12345",
        end_age="49.98765",
        cover="10000.55555",
        risk_premium_per_life_pm="12.123456785",
    )


def test_ext_fc_rate_round_trip_and_non_member_grain(
    cur,
    seeded,
):
    run_quote_id, quote_product_id, cats = (
        _dependencies(cur, seeded)
    )

    result_id = add_ext_fc_rate_result(
        cur,
        _record(
            run_quote_id,
            quote_product_id,
            cats[1],
        ),
    )

    row = cur.execute(
        """
        SELECT
            start_age,
            end_age,
            cover,
            risk_premium_per_life_pm
        FROM pricing.ext_fc_rate_result
        WHERE ext_fc_rate_result_id = ?
        """,
        result_id,
    ).fetchone()

    assert row.start_age == Decimal("40.1235")
    assert row.end_age == Decimal("49.9877")
    assert row.cover == Decimal("10000.5556")
    assert (
        row.risk_premium_per_life_pm
        == Decimal("12.12345679")
    )

    # Ext-FC rates are not member-grain results.
    assert cur.execute(
        """
        SELECT COUNT(*)
        FROM pricing.run_member
        WHERE run_quote_id = ?
        """,
        run_quote_id,
    ).fetchval() == 0


def test_duplicate_ext_fc_rate_grain_is_rejected(
    cur,
    seeded,
):
    run_quote_id, quote_product_id, cats = (
        _dependencies(cur, seeded)
    )

    record = _record(
        run_quote_id,
        quote_product_id,
        cats[1],
    )

    add_ext_fc_rate_result(cur, record)

    cur.execute(
        "SAVE TRANSACTION duplicate_ext_fc"
    )

    try:
        add_ext_fc_rate_result(cur, record)
    except pyodbc.IntegrityError:
        cur.execute(
            "ROLLBACK TRANSACTION duplicate_ext_fc"
        )
    else:
        raise AssertionError(
            "Duplicate Ext-FC rate-card grain was accepted"
        )
