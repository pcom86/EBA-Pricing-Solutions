"""Age-band validator characterisation: a matrix of range and threshold cases that reaches
every branch of rules.age_band_validation.validate_inclusive_ranges and
validate_increasing_thresholds (blank/interrupted rows, required/numeric/negative/whole
checks, value columns, start>end, inclusive overlap, out-of-order, gap rule, all flag
combinations, dict/object/bare-value rows). The ported DEV tests check selected outcomes;
this pins the complete issue list for every case.
Regenerate deliberately with:  python tests/run_tests.py --update-golden -k age_band_rules"""
import os
import _support as S

from dataclasses import dataclass


@dataclass
class Band:
    start_age: object = None
    end_age: object = None
    cover: object = None
    benefit_pct: object = None


@dataclass
class Threshold:
    start_age: object = None


def B(*values):
    return Band(*values)


RANGE_CASES = {
    "empty": [],
    "all_blank": [B(), B(" ", "")],
    "single_ok": [B(0, 15, 1000, 1)],
    "contiguous": [B(0, 15, 1000, 1), B(16, 20, 2000, 1), B(21, 64, 3000, 1)],
    "shared_boundary": [B(0, 15, 1000, 1), B(15, 20, 2000, 1)],
    "overlap": [B(0, 15, 1000, 1), B(14, 20, 2000, 1)],
    "overlap_three_way": [B(0, 30, 1, 1), B(10, 40, 1, 1), B(20, 50, 1, 1)],
    "gap": [B(0, 15, 1000, 1), B(17, 20, 2000, 1)],
    "gap_fraction": [B(0, 15.5, 1000, 1), B(17, 20, 2000, 1)],
    "reverse": [B(20, 10, 1000, 1)],
    "negative_start": [B(-1, 15, 1000, 1)],
    "negative_end": [B(0, -2, 1000, 1)],
    "negative_value": [B(0, 15, -1, 1)],
    "fraction_ages": [B(0.5, 15.5, 1000, 1)],
    "missing_end": [B(0, None, 1000, 1)],
    "missing_start": [B(None, 15, 1000, 1)],
    "missing_value": [B(0, 15, None, 1)],
    "text_values": [B("abc", "x1", "lots", "n/a")],
    "numeric_strings": [B(" 0 ", "15", "1000.0", "1"), B("16", " 20", "2000", "1")],
    "bool_values": [B(True, False, True, 1)],
    "inf_nan": [B(float("inf"), float("nan"), 1, 1)],
    "trailing_blanks": [B(0, 15, 1, 1), B(16, 20, 1, 1), B(), B()],
    "interrupted": [B(0, 15, 1, 1), B(), B(16, 20, 1, 1)],
    "leading_blank": [B(), B(0, 15, 1, 1)],
    "out_of_order": [B(30, 40, 1, 1), B(0, 10, 1, 1)],
    "out_of_order_and_overlap": [B(30, 40, 1, 1), B(35, 50, 1, 1), B(0, 10, 1, 1)],
    "equal_start_disjoint_impossible": [B(10, 10, 1, 1), B(10, 12, 1, 1)],
    "error_row_excluded_from_overlap": [B(0, 15, 1, 1), B(10, 20, None, 1), B(16, 30, 1, 1)],
    "everything": [B(), B("x", -3, -1, None), B(5, 4, 1, 1), B(0, 15.5, 1, 1), B(10, 20, 1, 1), B(1, 2, 1, 1)],
    "dict_rows": [{"start_age": 0, "end_age": 15, "cover": 1}, {"start_age": 16, "end_age": 20}],
    "value_only_row": [B(None, None, 1000, None)],
}

RANGE_VARIANTS = {
    "default": dict(),
    "cover": dict(value_attrs=("cover",)),
    "cover_benefit": dict(value_attrs=("cover", "benefit_pct")),
    "require_one": dict(require_at_least_one=True),
    "fractions_ok": dict(require_whole_ages=False),
    "no_gaps": dict(value_attrs=("cover",), allow_gaps=False),
    "no_gaps_fractions": dict(allow_gaps=False, require_whole_ages=False),
    "calculator": dict(start_attr="min_age", end_attr="max_age", require_at_least_one=True,
                       require_whole_ages=True, allow_gaps=True),
}


@dataclass
class CalcBand:
    min_age: object = None
    max_age: object = None


def _as_calc(rows):
    out = []
    for r in rows:
        if isinstance(r, dict):
            out.append({"min_age": r.get("start_age"), "max_age": r.get("end_age")})
        else:
            out.append(CalcBand(r.start_age, r.end_age))
    return out


THRESHOLD_CASES = {
    "empty": [],
    "all_blank": [Threshold(), Threshold("  ")],
    "increasing": [Threshold(15), Threshold(20), Threshold(30)],
    "trailing_blank": [Threshold(15), Threshold(20), Threshold()],
    "duplicate": [Threshold(15), Threshold(15), Threshold(30)],
    "descending": [Threshold(15), Threshold(14), Threshold(30)],
    "interrupted": [Threshold(15), Threshold(), Threshold(30)],
    "negative": [Threshold(-1), Threshold(5)],
    "text": [Threshold("abc"), Threshold("20")],
    "fractions": [Threshold(15.5), Threshold(20.5)],
    "bare_values": [15, "20", 25.0, "", 30],
    "bare_bad": [15, "x", -2, 10],
    "dicts": [{"start_age": 20}, {"start_age": 10}],
    "bools_inf": [Threshold(True), Threshold(float("inf")), Threshold(40)],
    "invalid_between": [Threshold(10), Threshold("bad"), Threshold(5)],
}

THRESHOLD_VARIANTS = {
    "default": dict(),
    "require_one": dict(require_at_least_one=True),
    "whole": dict(require_whole_ages=True),
    "orb_card": dict(require_at_least_one=False, require_whole_ages=False),
}


def run_all(module):
    out = {"ranges": {}, "thresholds": {}}
    for case, rows in RANGE_CASES.items():
        for variant, kwargs in RANGE_VARIANTS.items():
            data = _as_calc(rows) if variant == "calculator" else rows
            out["ranges"][f"{case}/{variant}"] = module.validate_inclusive_ranges(data, **kwargs)
    for case, rows in THRESHOLD_CASES.items():
        for variant, kwargs in THRESHOLD_VARIANTS.items():
            out["thresholds"][f"{case}/{variant}"] = module.validate_increasing_thresholds(rows, **kwargs)
    return out


def test_age_band_matrix_matches_golden():
    import rules.age_band_validation as BV
    S.check_golden("age_band_matrix", run_all(BV))


def test_none_input_is_empty():
    import rules.age_band_validation as BV
    assert BV.validate_inclusive_ranges(None) == []
    assert BV.validate_increasing_thresholds(None) == []


if __name__ == "__main__":
    from tests.run_tests import main
    sys.exit(main(["--file", __file__]))
