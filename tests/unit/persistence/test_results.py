from __future__ import annotations

from decimal import Decimal

import pytest

from BackendEngine.pricing_engine.persistence.results import (
    AggregatePricingResult,
    MemberPricingResult,
    age,
    annuity,
    canonical_json_text,
    money,
    rate,
)


UUID_1 = "00000000-0000-0000-0000-000000000001"
UUID_2 = "00000000-0000-0000-0000-000000000002"


@pytest.mark.parametrize(
    ("raw", "expected"),
    [
        ("1.23444", Decimal("1.2344")),
        ("1.23445", Decimal("1.2345")),
        ("-1.23445", Decimal("-1.2345")),
        (1.00505, Decimal("1.0051")),
        (Decimal("123456.78995"), Decimal("123456.7900")),
    ],
)
def test_money_uses_explicit_half_up_rounding(raw, expected):
    assert money(raw, "amount") == expected


def test_float_conversion_avoids_binary_artifacts():
    assert money(
        0.1 + 0.2,
        "amount",
    ) == Decimal("0.3000")


@pytest.mark.parametrize(
    ("raw", "expected"),
    [
        ("0.12345678904", Decimal("0.1234567890")),
        ("0.12345678905", Decimal("0.1234567891")),
    ],
)
def test_rate_rounding(raw, expected):
    assert rate(raw, "rate") == expected


def test_age_rounding():
    assert age("42.12345", "age") == Decimal("42.1235")


def test_annuity_rounding():
    assert annuity(
        "12.123456785",
        "annuity",
    ) == Decimal("12.12345679")


@pytest.mark.parametrize(
    "raw",
    [
        "NaN",
        "Infinity",
        "-Infinity",
        float("nan"),
        float("inf"),
    ],
)
def test_non_finite_numbers_are_rejected(raw):
    with pytest.raises(ValueError):
        money(raw, "amount")


def test_booleans_are_rejected_as_numeric():
    with pytest.raises(TypeError):
        money(True, "amount")


def test_result_json_requires_object_or_array():
    with pytest.raises(ValueError):
        canonical_json_text(
            "100",
            field="result_json",
        )


def test_result_json_is_canonical():
    assert canonical_json_text(
        '{"z":2,"a":1}',
        field="result_json",
    ) == '{"a":1,"z":2}'


def test_member_result_rejects_invalid_run_member_id():
    with pytest.raises(ValueError):
        MemberPricingResult(
            run_quote_id=UUID_1,
            run_member_id=0,
            quote_product_id=UUID_2,
        )


def test_member_result_rejects_malformed_json():
    with pytest.raises(ValueError):
        MemberPricingResult(
            run_quote_id=UUID_1,
            run_member_id=1,
            quote_product_id=UUID_2,
            result_json="{bad",
        )


def test_aggregate_rejects_negative_member_count():
    with pytest.raises(ValueError):
        AggregatePricingResult(
            run_quote_id=UUID_1,
            quote_product_id=UUID_2,
            quote_context_code="TECHNICAL",
            number_of_members=-1,
            config_hash="a" * 64,
        )


def test_aggregate_rejects_invalid_hash():
    with pytest.raises(ValueError):
        AggregatePricingResult(
            run_quote_id=UUID_1,
            quote_product_id=UUID_2,
            quote_context_code="TECHNICAL",
            number_of_members=1,
            config_hash="not-a-hash",
        )


def test_aggregate_accepts_null_category():
    record = AggregatePricingResult(
        run_quote_id=UUID_1,
        quote_product_id=UUID_2,
        category_config_id=None,
        quote_context_code="TECHNICAL",
        number_of_members=0,
        config_hash="a" * 64,
    )

    assert record.category_config_id is None
