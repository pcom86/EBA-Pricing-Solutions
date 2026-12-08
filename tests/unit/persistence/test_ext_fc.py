from __future__ import annotations

from decimal import Decimal

import polars as pl
import pytest

from BackendEngine.pricing_engine.persistence.ext_fc import (
    ExtFCRateResult,
    rate_card_value,
)
from BackendEngine.pricing_engine.persistence.mapper import (
    map_ext_fc_results,
)


UUID_1 = "00000000-0000-0000-0000-000000000001"
UUID_2 = "00000000-0000-0000-0000-000000000002"
UUID_3 = "00000000-0000-0000-0000-000000000003"


def _record(**overrides):
    values = dict(
        run_quote_id=UUID_1,
        quote_product_id=UUID_2,
        category_config_id=UUID_3,
        relative_type="Parent",
        band_index=1,
        start_age=40,
        end_age=49,
        cover=10000,
        risk_premium_per_life_pm="12.123456785",
    )
    values.update(overrides)
    return ExtFCRateResult(**values)


def test_rate_card_precision_is_explicit():
    assert rate_card_value(
        "12.123456785",
        "rate",
    ) == Decimal("12.12345679")


def test_ext_fc_rejects_invalid_age_band():
    with pytest.raises(ValueError):
        _record(
            start_age=50,
            end_age=49,
        )


def test_ext_fc_rejects_negative_values():
    with pytest.raises(ValueError):
        _record(cover=-1)

    with pytest.raises(ValueError):
        _record(
            risk_premium_per_life_pm=-0.01
        )


def test_live_ext_fc_frame_shape_maps_without_members():
    rows = []

    for category in range(1, 7):
        for band_index in range(5):
            rows.append(
                {
                    "category_number": category,
                    "relative_type": "Parent",
                    "band_index": band_index,
                    "start_age": 30 + band_index * 10,
                    "end_age": 39 + band_index * 10,
                    "cover": 10000 + category,
                    "risk_premium_per_life_pm": (
                        1.12345678 + band_index
                    ),
                }
            )

    frame = pl.DataFrame(rows)

    mapped = map_ext_fc_results(
        frame,
        run_quote_id=UUID_1,
        quote_product_id=UUID_2,
        category_config_ids={
            category: (
                "00000000-0000-0000-0000-"
                f"{category:012d}"
            )
            for category in range(1, 7)
        },
    )

    assert len(mapped) == 30
    assert {
        item.category_config_id
        for item in mapped
    }
    assert not hasattr(mapped[0], "run_member_id")
