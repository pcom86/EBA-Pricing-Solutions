"""Census validation characterisation: a synthetic row matrix that reaches every rule and
branch of rules.member_data.validate_census (gender, DOB/age, salary, status, disability
date, categories with and without scheme codes, SA ID sanity, Allow/Investigate flags,
duplicate and possible-duplicate detection, blank padding rows). The existing golden census
only exercises 7 paths; this pins the rest.
Regenerate deliberately with:  python tests/run_tests.py --update-golden -k census_rules"""
import os
import sys
import _support as S

import copy
import dataclasses
import datetime as dt

CALC = S.FIXED_DATE
SCHEME_CODES = {1000, 1001, 1002}


def years_before(n, days=0):
    try:
        d = CALC.replace(year=CALC.year - n)
    except ValueError:                       # 29 Feb
        d = CALC.replace(year=CALC.year - n, day=28)
    return d - dt.timedelta(days=days)


def luhn_digit(base12):
    total = 0
    for i, ch in enumerate(reversed(base12 + "0")):
        d = int(ch)
        if i % 2 == 1:
            d = d * 2 - 9 if d * 2 > 9 else d * 2
        total += d
    return str((10 - total % 10) % 10)


def sa_id(dob, female=False, good_checksum=True):
    """Synthetic SA-format ID (never a real person: sequence digits are fixed test values)."""
    base = f"{dob.year % 100:02d}{dob.month:02d}{dob.day:02d}{'0123' if female else '5123'}08"
    check = luhn_digit(base)
    if not good_checksum:
        check = str((int(check) + 1) % 10)
    return base + check


def matrix_rows():
    """Deterministic synthetic rows; each tuple is (label, overrides)."""
    from rules.member_data import MemberRow
    adult = years_before(40)
    cases = [
        ("clean", {}),
        ("gender_missing", {"gender": ""}), ("gender_lower_padded", {"gender": " m "}),
        ("gender_invalid", {"gender": "X"}), ("gender_word", {"gender": "Male"}),
        ("dob_missing", {"dob": ""}), ("dob_garbage", {"dob": "not a date"}),
        ("dob_today", {"dob": CALC.isoformat()}), ("dob_future", {"dob": (CALC + dt.timedelta(days=9)).isoformat()}),
        ("age_10", {"dob": years_before(10).isoformat()}), ("age_15_exact", {"dob": years_before(15).isoformat()}),
        ("age_14_day_before_15", {"dob": years_before(15, days=-1).isoformat()}),
        ("age_75_exact", {"dob": years_before(75).isoformat()}), ("age_76", {"dob": years_before(76).isoformat()}),
        ("dob_bad_allowed", {"dob": "", "dob_flag": "allow", "member_id": "SYNM-A1"}),
        ("dob_old_allowed_padded", {"dob": years_before(80).isoformat(), "dob_flag": " ALLOW "}),
        ("dob_ok_stale_investigate", {"dob_flag": "Investigate"}), ("dob_ok_stale_allow", {"dob_flag": "Allow"}),
        ("salary_none", {"salary": None}), ("salary_zero", {"salary": 0.0}), ("salary_negative", {"salary": -5.0}),
        ("salary_999", {"salary": 999.0}), ("salary_1000", {"salary": 1000.0}),
        ("salary_max", {"salary": 10_000_000.0}), ("salary_above_max", {"salary": 10_000_001.0}),
        ("salary_bad_allowed", {"salary": 0.0, "sal_flag": "Allow"}),
        ("status_missing", {"status": ""}), ("status_lower", {"status": "a"}), ("status_invalid", {"status": "X"}),
        ("status_s_padded", {"status": "s "}), ("status_p", {"status": "P"}),
        ("db_no_date", {"status": "DB"}), ("db_garbage_date", {"status": "DB", "date_of_disability": "nope"}),
        ("db_future_date", {"status": "DB", "date_of_disability": (CALC + dt.timedelta(days=3)).isoformat()}),
        ("db_before_dob", {"status": "DB", "date_of_disability": (adult - dt.timedelta(days=3)).isoformat()}),
        ("db_valid", {"status": "DB", "date_of_disability": (CALC - dt.timedelta(days=100)).isoformat()}),
        ("db_bad_dob_valid_date", {"status": "DB", "dob": "", "date_of_disability": "2025-01-01"}),
        ("active_with_dis_date", {"date_of_disability": "2025-01-01"}),
        ("active_with_garbage_dis_date", {"date_of_disability": "nope"}),
        ("cat_1000", {"gla_cat": 1000}), ("cat_1019", {"gla_cat": 1019}), ("cat_1020", {"gla_cat": 1020}),
        ("cat_999", {"fc_cat": 999}), ("cat_text_num", {"gip_cat": "1001"}), ("cat_fraction", {"tip_cat": 1005.5}),
        ("cat_text", {"gla_cat": "abc"}), ("cat_blank_text", {"gla_cat": "  "}),
        ("cat_out_of_scheme", {"gla_cat": 1010, "fc_cat": 1001}),
        ("sa_id_ok_m", {"member_id": sa_id(adult)}),
        ("sa_id_ok_f", {"member_id": sa_id(adult, female=True), "gender": "F"}),
        ("sa_id_bad_checksum", {"member_id": sa_id(adult, good_checksum=False)}),
        ("sa_id_gender_mismatch", {"member_id": sa_id(adult, female=True)}),
        ("sa_id_dob_mismatch", {"member_id": sa_id(years_before(41))}),
        ("sa_id_month_13", {"member_id": "8613015123089"}), ("id_alnum", {"member_id": "ABC123"}),
        ("id_12_digits", {"member_id": "861301512308"}),
        ("blank_padding", None),
        ("blank_with_allow_flag", {"__blank__": True, "dob_flag": "Allow", "sal_flag": "allow"}),
        ("dup_id_a", {"member_id": "SYNM-DUP", "name": "Synthetic Dup A"}),
        ("dup_id_b", {"member_id": "SYNM-DUP", "name": "Synthetic Dup B", "salary": 1.0}),
        ("dup_id3_a", {"member_id": "SYNM-TRI"}), ("dup_id3_b", {"member_id": "SYNM-TRI"}),
        ("dup_id3_c", {"member_id": "SYNM-TRI", "name": ""}),
        ("fp_blank_id_a", {"member_id": "", "name": "Synthetic Twin"}),
        ("fp_blank_id_b", {"member_id": "SYNM-TW2", "name": "synthetic twin "}),
        ("fp_both_ids_a", {"member_id": "SYNM-Q1", "name": "Synthetic Same"}),
        ("fp_both_ids_b", {"member_id": "SYNM-Q2", "name": "Synthetic Same"}),
        ("fp_investigate_a", {"member_id": "", "name": "Synthetic Odd", "status": "X"}),
        ("fp_investigate_b", {"member_id": "", "name": "Synthetic Odd"}),
        ("fp_and_id_dup_a", {"member_id": "SYNM-MIX", "name": "Synthetic Mix"}),
        ("fp_and_id_dup_b", {"member_id": "SYNM-MIX", "name": "Synthetic Mix"}),
        ("fp_and_id_dup_c", {"member_id": "", "name": "Synthetic Mix"}),
        ("no_name_with_id", {"name": "", "member_id": "SYNM-NONAME"}),
        ("everything_wrong", {"gender": "Q", "dob": "", "salary": -1.0, "status": "", "gla_cat": 5,
                              "member_id": sa_id(adult, good_checksum=False)}),
    ]
    rows = []
    for i, (label, overrides) in enumerate(cases):
        if overrides is None or (overrides or {}).get("__blank__"):
            m = MemberRow()
            for k, v in (overrides or {}).items():
                if k != "__blank__":
                    setattr(m, k, v)
        else:
            base = dict(name=f"Synthetic Matrix {i:03d}", member_id=f"SYNM{i:05d}", gender="M",
                        dob=adult.isoformat(), salary=250_000.0, status="A")
            base.update(overrides)
            m = MemberRow(**{k: v for k, v in base.items() if k in {f.name for f in dataclasses.fields(MemberRow)}})
        rows.append((label, m))
    return rows


def run_matrix(validate):
    """{variant: {"issues": [...], "rows_after": {label: row}}} for codes None / scheme codes."""
    out = {}
    for variant, codes in (("no_scheme_codes", None), ("scheme_codes", SCHEME_CODES)):
        labelled = copy.deepcopy(matrix_rows())
        rows = [m for _, m in labelled]
        issues = validate(rows, CALC, codes) if codes is not None else validate(rows, CALC)
        out[variant] = {"issues": issues, "rows_after": {label: m for label, m in labelled}}
    return out


def test_branch_matrix_matches_golden():
    from rules.member_data import validate_census
    S.check_golden("census_branch_matrix", run_matrix(validate_census))


def test_validation_is_idempotent():
    from rules.member_data import validate_census
    rows = [m for _, m in copy.deepcopy(matrix_rows())]
    first = S.canonical(validate_census(rows, CALC, SCHEME_CODES)) + S.canonical(rows)
    second = S.canonical(validate_census(rows, CALC, SCHEME_CODES)) + S.canonical(rows)
    assert first == second, "re-validating an already validated census changed the result"


def test_master_choices_are_accepted_and_unknown_pasted_flags_are_cleared():
    from rules import category_master_data as master
    from rules.member_data import MemberRow, validate_census

    for gender in master.options("MEMBER_GENDER"):
        for status in master.options("MEMBER_STATUS"):
            row = MemberRow(name="Synthetic", member_id="synthetic", gender=gender,
                            dob=years_before(40).isoformat(), salary=50000, status=status,
                            date_of_disability="2025-01-01" if status == "DB" else "")
            issues = validate_census([row], CALC)
            assert not [issue for issue in issues if issue.field in ("gender", "status")]
    row.gender = "X"
    row.status = "X"
    row.dob_flag = row.sal_flag = "unknown pasted value"
    issues = validate_census([row], CALC)
    assert {"gender", "status"} <= {issue.field for issue in issues}
    assert row.dob_flag == row.sal_flag == ""


if __name__ == "__main__":
    from tests.run_tests import main
    sys.exit(main(["--file", __file__]))
