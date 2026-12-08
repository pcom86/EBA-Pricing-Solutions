"""
Pure DEV tests for shared age-band validation.

Run directly:
    python tests/test_age_band_validation.py
"""

import os
import sys
from dataclasses import dataclass

import _support


from rules import age_band_validation as BV
from calculators import age_benefit as AB


@dataclass
class RangeBand:
    start_age: object = None
    end_age: object = None
    cover: object = None


@dataclass
class Threshold:
    start_age: object = None


def messages(issues):
    return [
        issue.message
        for issue in issues
    ]


def test_inclusive_contiguous_ranges():
    issues = BV.validate_inclusive_ranges(
        [
            RangeBand(0, 15, 1000),
            RangeBand(16, 20, 2000),
        ],
        value_attrs=("cover",),
    )

    assert issues == []


def test_inclusive_overlap():
    issues = BV.validate_inclusive_ranges(
        [
            RangeBand(0, 15, 1000),
            RangeBand(14, 20, 2000),
        ],
        value_attrs=("cover",),
    )

    assert any(
        "Band 2 overlaps Band 1"
        in message
        for message in messages(issues)
    )


def test_shared_boundary_is_overlap():
    issues = BV.validate_inclusive_ranges(
        [
            RangeBand(0, 15, 1000),
            RangeBand(15, 20, 2000),
        ],
        value_attrs=("cover",),
    )

    assert any(
        "overlaps"
        in message
        for message in messages(issues)
    )


def test_gap_allowed_by_default():
    issues = BV.validate_inclusive_ranges(
        [
            RangeBand(0, 15, 1000),
            RangeBand(17, 20, 2000),
        ],
        value_attrs=("cover",),
        allow_gaps=True,
    )

    assert issues == []


def test_gap_can_be_disallowed():
    issues = BV.validate_inclusive_ranges(
        [
            RangeBand(0, 15, 1000),
            RangeBand(17, 20, 2000),
        ],
        value_attrs=("cover",),
        allow_gaps=False,
    )

    assert any(
        "without a gap"
        in message
        for message in messages(issues)
    )


def test_reverse_range():
    issues = BV.validate_inclusive_ranges(
        [
            RangeBand(20, 10, 1000),
        ],
        value_attrs=("cover",),
    )

    assert any(
        "must not exceed"
        in message
        for message in messages(issues)
    )


def test_negative_range_values():
    age_issues = BV.validate_inclusive_ranges(
        [
            RangeBand(-1, 15, 1000),
        ],
        value_attrs=("cover",),
    )

    cover_issues = BV.validate_inclusive_ranges(
        [
            RangeBand(0, 15, -1),
        ],
        value_attrs=("cover",),
    )

    assert any(
        "start age cannot be negative"
        in message
        for message in messages(age_issues)
    )

    assert any(
        "cover cannot be negative"
        in message
        for message in messages(cover_issues)
    )


def test_partial_range_rows():
    missing_end = BV.validate_inclusive_ranges(
        [
            RangeBand(0, None, 1000),
        ],
        value_attrs=("cover",),
    )

    missing_cover = BV.validate_inclusive_ranges(
        [
            RangeBand(0, 15, None),
        ],
        value_attrs=("cover",),
    )

    assert any(
        "requires an end age"
        in message
        for message in messages(missing_end)
    )

    assert any(
        "requires cover"
        in message
        for message in messages(missing_cover)
    )


def test_trailing_blank_range_rows_ignored():
    issues = BV.validate_inclusive_ranges(
        [
            RangeBand(0, 15, 1000),
            RangeBand(16, 20, 2000),
            RangeBand(),
            RangeBand(),
        ],
        value_attrs=("cover",),
    )

    assert issues == []


def test_internal_blank_range_row_invalid():
    issues = BV.validate_inclusive_ranges(
        [
            RangeBand(0, 15, 1000),
            RangeBand(),
            RangeBand(16, 20, 2000),
        ],
        value_attrs=("cover",),
    )

    assert any(
        "blank between populated bands"
        in message
        for message in messages(issues)
    )


def test_out_of_order_disjoint_ranges():
    issues = BV.validate_inclusive_ranges(
        [
            RangeBand(30, 40, 1000),
            RangeBand(0, 10, 2000),
        ],
        value_attrs=("cover",),
    )

    assert any(
        "must start after"
        in message
        for message in messages(issues)
    )


def test_whole_age_requirement():
    issues = BV.validate_inclusive_ranges(
        [
            RangeBand(0.5, 15, 1000),
        ],
        value_attrs=("cover",),
        require_whole_ages=True,
    )

    assert any(
        "whole number"
        in message
        for message in messages(issues)
    )


def test_valid_orb_thresholds():
    issues = BV.validate_increasing_thresholds(
        [
            Threshold(15),
            Threshold(20),
            Threshold(30),
            Threshold(),
        ]
    )

    assert issues == []


def test_duplicate_orb_threshold():
    issues = BV.validate_increasing_thresholds(
        [
            Threshold(15),
            Threshold(15),
            Threshold(30),
        ]
    )

    assert any(
        "must be greater"
        in message
        for message in messages(issues)
    )


def test_descending_orb_threshold():
    issues = BV.validate_increasing_thresholds(
        [
            Threshold(15),
            Threshold(14),
            Threshold(30),
        ]
    )

    assert any(
        "must be greater"
        in message
        for message in messages(issues)
    )


def test_internal_blank_orb_threshold():
    issues = BV.validate_increasing_thresholds(
        [
            Threshold(15),
            Threshold(),
            Threshold(30),
        ]
    )

    assert any(
        "blank between populated thresholds"
        in message
        for message in messages(issues)
    )


def test_negative_orb_threshold():
    issues = BV.validate_increasing_thresholds(
        [
            Threshold(-1),
        ]
    )

    assert any(
        "cannot be negative"
        in message
        for message in messages(issues)
    )


def test_decimal_orb_threshold_allowed_for_now():
    issues = BV.validate_increasing_thresholds(
        [
            Threshold(15.5),
            Threshold(20.5),
        ],
        require_whole_ages=False,
    )

    assert issues == []


def test_age_calculator_backward_compatible_valid():
    bands = [
        AB.AgeBand(
            0,
            40,
            AB.BAND_FLAT,
            100000.0,
        ),
        AB.AgeBand(
            41,
            65,
            AB.BAND_MULTIPLE,
            3.0,
            500000.0,
        ),
    ]

    assert AB.validate_bands(bands) is None


def test_age_calculator_boundary_overlap():
    bands = [
        AB.AgeBand(
            0,
            15,
            AB.BAND_FLAT,
            1000.0,
        ),
        AB.AgeBand(
            15,
            20,
            AB.BAND_FLAT,
            2000.0,
        ),
    ]

    result = AB.validate_bands(bands)

    assert result is not None
    assert "overlap" in result.lower()


def test_age_calculator_overlap_example():
    bands = [
        AB.AgeBand(
            0,
            15,
            AB.BAND_FLAT,
            1000.0,
        ),
        AB.AgeBand(
            14,
            20,
            AB.BAND_FLAT,
            2000.0,
        ),
    ]

    result = AB.validate_bands(bands)

    assert result is not None
    assert "overlap" in result.lower()


def test_age_calculator_gap_allowed():
    bands = [
        AB.AgeBand(
            0,
            15,
            AB.BAND_FLAT,
            1000.0,
        ),
        AB.AgeBand(
            17,
            20,
            AB.BAND_FLAT,
            2000.0,
        ),
    ]

    assert AB.validate_bands(bands) is None


def test_age_calculator_bad_kind():
    bands = [
        AB.AgeBand(
            0,
            15,
            "Unknown",
            1000.0,
        ),
    ]

    result = AB.validate_bands(bands)

    assert result is not None
    assert "type must be one of" in result


def test_age_calculator_negative_value_preserved():
    bands = [
        AB.AgeBand(
            0,
            15,
            AB.BAND_FLAT,
            -1.0,
        ),
    ]

    assert (
        AB.validate_bands(bands)
        == "Ages and values cannot be negative."
    )


def run():
    tests = [
        value
        for name, value in sorted(globals().items())
        if name.startswith("test_")
        and callable(value)
    ]

    for test in tests:
        test()
        print(
            "PASS",
            test.__name__
        )

    print(
        f"\n{len(tests)} DEV age-band tests passed"
    )


if __name__ == "__main__":
    run()
