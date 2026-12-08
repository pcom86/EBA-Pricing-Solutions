from __future__ import annotations

from datetime import date

import pytest

from BackendEngine.pricing_engine.persistence.quotes import (
    QuoteProductRecord,
    QuoteVersionRecord,
    canonical_json,
    create_quote,
    validate_json_text,
)


class NoExecuteCursor:
    def execute(self, *_args, **_kwargs):
        raise AssertionError(
            "SQL must not execute for invalid local input"
        )


def test_canonical_json_is_order_independent():
    left = canonical_json(
        {
            "z": 2,
            "a": {
                "b": 2,
                "a": 1,
            },
        }
    )
    right = canonical_json(
        {
            "a": {
                "a": 1,
                "b": 2,
            },
            "z": 2,
        }
    )

    assert left == right
    assert left == '{"a":{"a":1,"b":2},"z":2}'


def test_validate_json_text_returns_canonical_json():
    assert validate_json_text(
        '{ "z": 2, "a": 1 }',
        "config_json",
    ) == '{"a":1,"z":2}'


@pytest.mark.parametrize(
    "value",
    [
        "",
        "{not-json",
        "[1,",
    ],
)
def test_validate_json_text_rejects_malformed_json(value):
    with pytest.raises(ValueError):
        validate_json_text(
            value,
            "config_json",
        )


@pytest.mark.parametrize("sequence", [0, -1])
def test_create_quote_rejects_invalid_sequence_before_sql(
    sequence,
):
    with pytest.raises(ValueError):
        create_quote(
            NoExecuteCursor(),
            scheme_id=(
                "00000000-0000-0000-0000-000000000001"
            ),
            quote_sequence=sequence,
            quote_type_code="QUOTE",
            quote_group_code="CORE",
        )


@pytest.mark.parametrize("version", [0, -1])
def test_quote_version_rejects_invalid_version(version):
    with pytest.raises(ValueError):
        QuoteVersionRecord(
            quote_id=(
                "00000000-0000-0000-0000-000000000001"
            ),
            version_number=version,
            calculation_date=date(2026, 1, 1),
            quote_context_code="TECHNICAL",
            status_code="VALIDATED",
            config_schema_version="1.0",
            config_hash="a" * 64,
        )


def test_quote_product_rejects_malformed_json():
    with pytest.raises(ValueError):
        QuoteProductRecord(
            quote_version_id=(
                "00000000-0000-0000-0000-000000000001"
            ),
            product_id=1,
            config_json="{bad",
            config_schema_version="1.0",
            config_hash="a" * 64,
        )


def test_quote_product_rejects_invalid_hash():
    with pytest.raises(ValueError):
        QuoteProductRecord(
            quote_version_id=(
                "00000000-0000-0000-0000-000000000001"
            ),
            product_id=1,
            config_json="{}",
            config_schema_version="1.0",
            config_hash="not-a-hash",
        )
