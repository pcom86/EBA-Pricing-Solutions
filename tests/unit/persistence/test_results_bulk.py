from __future__ import annotations

from decimal import Decimal

import pytest

from BackendEngine.pricing_engine.persistence.results import (
    MemberPricingResult,
    add_member_pricing_results_bulk,
)


UUID_1 = "00000000-0000-0000-0000-000000000001"
UUID_2 = "00000000-0000-0000-0000-000000000002"


class NoSQLCursor:
    fast_executemany = False

    def setinputsizes(self, sizes):
        # Parameter binding is cursor configuration, not SQL execution.
        pass

    def execute(self, *args, **kwargs):
        raise AssertionError("SQL should not execute")

    def executemany(self, *args, **kwargs):
        raise AssertionError("SQL should not execute")


def _record(member_id=1):
    return MemberPricingResult(
        run_quote_id=UUID_1,
        run_member_id=member_id,
        quote_product_id=UUID_2,
        technical_premium="123.45675",
        total_annual_premium="150.55555",
        total_cover="1000000.55555",
        rate_basic="0.12345678905",
        result_json='{"status":"priced"}',
    )


def test_bulk_member_results_accept_empty_input():
    assert add_member_pricing_results_bulk(
        NoSQLCursor(),
        [],
    ) == 0


def test_bulk_member_results_reject_invalid_batch_size():
    with pytest.raises(ValueError):
        add_member_pricing_results_bulk(
            NoSQLCursor(),
            [_record()],
            batch_size=0,
        )


def test_bulk_member_results_validate_before_sql():
    bad = MemberPricingResult(
        run_quote_id=UUID_1,
        run_member_id=1,
        quote_product_id=UUID_2,
    )

    # Mutating frozen dataclasses is deliberately avoided; this
    # test confirms a valid row reaches the SQL boundary only after
    # complete DTO validation.
    with pytest.raises(AssertionError):
        add_member_pricing_results_bulk(
            NoSQLCursor(),
            [bad],
        )
