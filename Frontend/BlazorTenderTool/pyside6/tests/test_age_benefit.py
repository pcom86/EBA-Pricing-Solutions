"""Pure tests for the age-related benefit calculator (age maths, bands and the SAFE formula
evaluator). Runs with plain `python test_age_benefit.py` or under pytest — no Qt."""
import sys as _sys, os as _os
import _support

from datetime import date

import calculators.age_benefit as AB


def test_age_last_and_next_birthday():
    dob = date(1980, 6, 15)
    assert AB.age_on(dob, date(2026, 4, 1)) == 45           # birthday not yet reached
    assert AB.age_on(dob, date(2026, 6, 15)) == 46          # on the birthday
    assert AB.age_on(dob, date(2026, 4, 1), next_birthday=True) == 46


def test_leap_day_birthday():
    dob = date(2000, 2, 29)
    assert AB.age_on(dob, date(2026, 2, 28)) == 26          # 29 Feb -> 28 Feb in a non-leap year
    assert AB.age_on(dob, date(2026, 2, 27)) == 25


def test_band_validation_and_lookup():
    bands = [AB.AgeBand(0, 40, AB.BAND_FLAT, 100000.0),
             AB.AgeBand(41, 65, AB.BAND_MULTIPLE, 3.0, 500000.0)]
    assert AB.validate_bands(bands) is None
    assert AB.band_for(30, bands).value == 100000.0
    assert AB.band_for(70, bands) is None
    overlap = [AB.AgeBand(0, 50, AB.BAND_FLAT, 1.0), AB.AgeBand(40, 60, AB.BAND_FLAT, 2.0)]
    assert AB.validate_bands(overlap) == "The age bands overlap."
    assert AB.validate_bands([]) is not None
    assert AB.validate_bands([AB.AgeBand(60, 40, AB.BAND_FLAT, 1.0)]) is not None


def test_band_cover():
    flat = AB.AgeBand(0, 99, AB.BAND_FLAT, 250000.0)
    assert AB.cover_from_band(flat, None) == 250000.0
    mult = AB.AgeBand(0, 99, AB.BAND_MULTIPLE, 3.0, 500000.0)
    assert AB.cover_from_band(mult, 100000.0) == 300000.0
    assert AB.cover_from_band(mult, 250000.0) == 500000.0   # capped
    assert AB.cover_from_band(mult, None) is None           # a multiple needs a salary


def test_formula_basic_and_cap():
    assert AB.eval_formula("salary*3", 40, 100000.0) == 300000.0
    assert AB.eval_formula("IF(age<50, salary*3, salary*2)", 40, 100000.0) == 300000.0
    assert AB.eval_formula("IF(age<50, salary*3, salary*2)", 60, 100000.0) == 200000.0
    assert AB.eval_formula("MIN(salary*3, 500000)", 40, 250000.0) == 500000.0
    assert AB.eval_formula("=salary * 2", 40, 100000.0) == 200000.0   # leading = and spaces
    assert AB.apply_cap(800000.0, 500000.0) == 500000.0
    assert AB.apply_cap(400000.0, 0) == 400000.0                      # 0 = no cap
    assert AB.formula_uses_salary("age*2") is False
    assert AB.formula_uses_salary("IF(age>1, SALARY, 0)") is True


def test_formula_rejects_unsafe_and_bad():
    for bad in ["__import__('os')", "open('x')", "age.__class__", "foo(age)", "1/0", "age +"]:
        try:
            AB.eval_formula(bad, 30, 1000.0)
            assert False, f"expected failure for {bad!r}"
        except AB.FormulaError:
            pass


class _Row:
    def __init__(self, dob, salary, cat):
        self.dob, self.salary, self.category_flag = dob, salary, cat


def test_compute_over_rows():
    rows = [
        _Row("15/06/1980", 100000.0, 1000),   # age 45 on 2026-04-01 -> multiple 3 = 300000
        _Row("15/06/2010", 50000.0, 1000),    # age 15 -> flat band 100000
        _Row("notadate", 100000.0, 1000),     # bad DOB -> skipped
        _Row("15/06/1980", None, 1000),       # multiple needs salary -> skipped
        _Row("15/06/1980", 100000.0, 1001),   # other category -> untouched
    ]
    bands = [AB.AgeBand(0, 40, AB.BAND_FLAT, 100000.0),
             AB.AgeBand(41, 99, AB.BAND_MULTIPLE, 3.0)]
    calc, needs = AB.make_band_calculator(bands)
    res = AB.compute(rows, 1000, date(2026, 4, 1), False, calc, needs)
    assert res.matched == [0, 1, 2, 3]
    assert res.values[0] == 300000.0 and res.values[1] == 100000.0
    assert res.calculated == 2 and res.skipped == 2


if __name__ == "__main__":
    fns = [v for k, v in sorted(globals().items()) if k.startswith("test_")]
    for fn in fns:
        fn(); print("PASS", fn.__name__)
    print(f"\n{len(fns)} tests passed")
