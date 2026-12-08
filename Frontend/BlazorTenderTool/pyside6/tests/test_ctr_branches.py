"""CTR export characterisation beyond the golden sample: deterministic synthetic quotes with
every product allocated on a random subset of categories, random variants (LSDB/CI
'clear-opposite'), randomised flat fields (incl. locked benefit multiples and unset values),
randomised GIP/TIP/Ext-FC rich details, the Ext-FC population override, 1-20 categories
(padding rows), blank category names and randomised scheme inputs. Pins the CatInput-Save
and Scheme Details - Save sheets cell by cell.
Regenerate deliberately with:  python tests/run_tests.py --update-golden -k ctr_branches"""
import os
import sys
import _support as S

import dataclasses
import datetime as dt
import io
import random

PINNED_SEEDS = (11, 23)
PINNED_SHEETS = ("CatInput-Save", "Scheme Details - Save")
DETAIL_CODES = ("GIP", "TIP", "Extended Family Cover")


def _variant_keys(prod):
    raw = getattr(prod, "variants", None) or []
    if isinstance(raw, dict):
        return list(raw)
    return [getattr(v, "key", v) for v in raw]


def _random_field(rng, obj, spec):
    if not hasattr(obj, spec.key):
        return
    choices = list(getattr(spec, "choices", None) or [])
    kind = getattr(spec, "kind", "")
    if kind == "num":
        value = rng.choice([None, 0, 1, 2.5, 3, 65, 250000, 1500000])
    elif kind == "bool":
        value = rng.choice([True, False, None])
    elif choices:
        value = rng.choice(choices + [None, ""])
    else:
        value = rng.choice([None, "", "Synthetic text"])
    setattr(obj, spec.key, value)


def _jitter(rng, obj, depth=0):
    """Randomise numeric / bool / Yes-No leaves of a benefit_details object in place."""
    if depth > 4 or not dataclasses.is_dataclass(obj):
        return
    for f in dataclasses.fields(obj):
        v = getattr(obj, f.name)
        if isinstance(v, bool):
            setattr(obj, f.name, rng.random() < 0.5)
        elif isinstance(v, (int, float)) and rng.random() < 0.7:
            setattr(obj, f.name, rng.choice([0, 1, 2.5, 12, 24, 75]))
        elif v in ("Yes", "No"):
            setattr(obj, f.name, rng.choice(["Yes", "No"]))
        elif isinstance(v, list):
            for item in v:
                _jitter(rng, item, depth + 1)
        elif dataclasses.is_dataclass(v):
            _jitter(rng, v, depth + 1)


def _random_scheme(rng, s):
    for f in dataclasses.fields(s):
        v = getattr(s, f.name)
        if isinstance(v, bool):
            setattr(s, f.name, rng.random() < 0.5)
        elif isinstance(v, dt.date):
            if f.name == "effective_date_of_data":
                setattr(s, f.name, rng.choice([None, dt.date(2026, 1, 1)]))
        elif isinstance(v, (int, float)):
            setattr(s, f.name, rng.choice([0, 1, 2, 0.5, 12.5]))
        elif isinstance(v, str):
            setattr(s, f.name, rng.choice(["", v, f"Synthetic {f.name}"]))


def build_branch_state(seed):
    """Deterministic synthetic SchemeState reaching every CatInput / Scheme Details branch."""
    import products
    import benefits.benefit_details as BD
    from core.categories import CategorySet
    from rules.member_data import MASTER_SHEET

    rng = random.Random(seed)
    state = S.golden_state()
    cats = CategorySet()
    for i in range(rng.choice([1, 3, 7, 20])):
        cats.add(f"Synthetic Cat {i + 1}")
    if len(cats.items) > 1 and rng.random() < 0.6:
        cats.items[1].name = ""
    state.categories = cats
    codes = [c.code for c in cats.items]
    for q in state.quotes:
        q.allocation, q.benefits, q.benefit_details = {}, {}, {}
        for prod in products.PRODUCTS:
            keys = _variant_keys(prod)
            variant = rng.choice(keys) if keys else None
            if variant is not None:
                q.set_variant(prod.code, variant)
            for cat in codes:
                if rng.random() >= 0.6:
                    continue
                q.set_allocated(prod.code, cat, True)
                obj = prod.new_for(variant)
                for spec in prod.fields_for(variant):
                    _random_field(rng, obj, spec)
                q.benefits.setdefault(prod.code, {})[cat] = obj
                if prod.code in DETAIL_CODES and rng.random() < 0.7:
                    detail = BD.new_detail(prod.code)
                    _jitter(rng, detail)
                    q.benefit_details.setdefault(prod.code, {})[cat] = detail
        _random_scheme(rng, q.scheme)
        q.scheme_codes = {p.code: rng.choice(["", None, f"SYN-{p.code[:3]}"]) for p in products.PRODUCTS}
        for m in (q.members or {}).get(MASTER_SHEET) or []:
            if not m.is_blank():
                m.fc_cat = rng.choice(codes + [None])
    return state


def export_cells(state, quote, label):
    from dataio.ctr_export import export_ctr
    path = S.scratch_dir() / f"{label}.ctr"
    export_ctr(state, quote, str(path))
    cells = S.workbook_cells(path)
    return {sheet: cells.get(sheet, {}) for sheet in PINNED_SHEETS}


def test_branch_exports_match_golden():
    for seed in PINNED_SEEDS:
        state = build_branch_state(seed)
        S.check_golden(f"ctr_branch_s{seed}", {f"quote{qi + 1}": export_cells(state, q, f"s{seed}_q{qi}")
                                               for qi, q in enumerate(state.quotes)})



def test_extfc_population_override_written_on_every_row():
    """Ext-FC 'proportion males' / 'average annual salary' are scheme-wide computed figures:
    when known they overwrite the model on EVERY CatInput category row (padding included)."""
    import dataio.ctr_export as CE
    import dataio.ctr_catinput_layout as L
    from openpyxl.utils import get_column_letter
    cols = {path: c for c, path in CE._EXTFC_BD.items() if path in ("proportion_males", "average_annual_salary")}
    assert set(cols) == {"proportion_males", "average_annual_salary"}, cols
    forced = {"proportion_males": 0.4321, "average_annual_salary": 345678.0}
    original = CE.fc_covered_population_stats
    CE.fc_covered_population_stats = lambda q: (forced["proportion_males"], forced["average_annual_salary"])
    try:
        state = S.golden_state()
        cells = export_cells(state, state.quotes[0], "extfc_override")["CatInput-Save"]
    finally:
        CE.fc_covered_population_stats = original
    for n in range(1, CE.MAX_CATEGORIES + 1):
        row = L.CAT_ROW0 + n
        for path, col in cols.items():
            got = cells.get(f"{get_column_letter(col)}{row}")
            assert got == forced[path], (path, row, got)


def test_family_cover_population_survives_save_and_exports():
    from core.app_state import SchemeState
    from dataio.ctr_export import export_ctr
    from dataio.state_persistence import load_state_bytes, save_state_bytes
    from openpyxl import load_workbook
    from rules.member_data import MemberRow, fc_covered_population_stats

    for unit in ("Member", "Member & Spouse", "Member, Spouse & Child"):
        state = SchemeState()
        first = state.add_category("Synthetic A")
        second = state.add_category("Synthetic B")
        quote = state.active_quote()
        quote.scheme.calc_date = dt.date(2026, 4, 1)
        quote.set_allocated("FC", first.code, True)
        quote.benefit("FC", first.code).nra = 65
        quote.benefit("FC", first.code).family_unit = unit
        quote.members["Member Data - FC"] = [
            MemberRow(name="Synthetic A", gender="M", dob="1986-04-01", salary=1000.0, fc_cat=first.code),
            MemberRow(name="Synthetic B", gender="F", dob="1986-04-01", salary=2000.0, fc_cat=first.code),
            MemberRow(name="Synthetic C", gender="M", dob="1986-04-01", salary=9000.0, fc_cat=second.code),
        ]
        state = load_state_bytes(save_state_bytes(state))
        quote = state.active_quote()
        assert fc_covered_population_stats(quote) == (0.5, 1500.0)
        content = io.BytesIO()
        export_ctr(state, quote, content)
        content.seek(0)
        sheet = load_workbook(content, data_only=True)["CatInput-Save"]
        assert [(sheet[f"IM{row}"].value, sheet[f"IN{row}"].value) for row in (4, 5, 23)] == [(0.5, 1500)] * 3
        quote.set_allocated("FC", first.code, False)
        assert fc_covered_population_stats(quote) == (None, None)


def _export_workbook(state):
    from dataio.ctr_export import export_ctr
    from openpyxl import load_workbook

    content = io.BytesIO()
    export_ctr(state, state.active_quote(), content)
    content.seek(0)
    return load_workbook(content, data_only=False)


def _assert_literal(cell, value):
    assert cell.value == value, (cell.coordinate, cell.value, value)
    assert cell.data_type == "s", (cell.coordinate, cell.data_type)


def test_member_text_from_csv_is_literal_in_every_sheet():
    from core.app_state import SchemeState
    from dataio.census_csv import parse_census_text
    from rules.member_data import ALL_SHEETS, MemberRow

    values = ("=1+1", "=SUM(A1:A2)", "+1+1", "-1+1", "@SUM(A1:A2)",
              "Mohamed", "Employee 001", "ABC-123", "Total Package")
    parsed = parse_census_text("Member Name\n" + "\n".join(values))
    state = SchemeState()
    for sheet in ALL_SHEETS:
        state.active_quote().members[sheet] = [
            MemberRow(name=cells[0], member_id="Synthetic", salary=1234.5)
            for _, cells in parsed.rows
        ]
    workbook = _export_workbook(state)
    for sheet in ALL_SHEETS:
        for index, value in enumerate(values, start=3):
            _assert_literal(workbook[sheet].cell(index, 1), value)
        assert workbook[sheet]["E3"].value == 1234.5
        assert workbook[sheet]["E3"].data_type == "n"


def test_scheme_category_and_benefit_input_text_is_literal():
    from benefits.benefit_details import GIPTIPBenefit
    from core.app_state import SchemeState

    state = SchemeState()
    category = state.add_category("=1+1")
    quote = state.active_quote()
    quote.scheme.scheme_name = "=SUM(A1:A2)"
    quote.scheme_codes["GLA"] = "=1+1"
    quote.set_allocated("GLA", category.code, True)
    quote.benefit("GLA", category.code).ctc_definition = "=1+1"
    quote.set_allocated("FC", category.code, True)
    quote.benefit("FC", category.code).family_unit = "=1+1"
    quote.set_allocated("GIP", category.code, True)
    detail = GIPTIPBenefit()
    detail.initial.disability_type = "=SUM(A1:A2)"
    quote.benefit_details["GIP"] = {category.code: detail}

    workbook = _export_workbook(state)
    scheme = workbook["Scheme Details - Save"]
    _assert_literal(scheme["F3"], "=SUM(A1:A2)")
    _assert_literal(scheme["G3"], "=1+1")
    category_sheet = workbook["CatInput-Save"]
    for column in (18, 32, 48, 61, 69, 76, 92, 104, 112, 117, 122, 127, 132, 136, 155, 198, 243):
        _assert_literal(category_sheet.cell(4, column), "=1+1")
    _assert_literal(category_sheet.cell(4, 31), "=1+1")
    _assert_literal(category_sheet.cell(1, 148), "=1+1")
    _assert_literal(category_sheet.cell(4, 167), "=SUM(A1:A2)")


def test_ctr_keeps_numeric_date_and_blank_cell_semantics():
    from core.app_state import SchemeState
    from rules.member_data import MASTER_SHEET, MemberRow

    state = SchemeState()
    state.add_category("Employees")
    quote = state.active_quote()
    quote.scheme.scheme_name = "Total Package"
    quote.scheme.effective_date_of_data = dt.date(2026, 3, 1)
    quote.scheme.pct_commission_applied = 0.75
    quote.members[MASTER_SHEET] = [
        MemberRow(name="Mohamed", member_id="Employee 001", dob="01/03/1990", salary=1234.5),
        MemberRow(name="ABC-123", salary=None),
    ]
    workbook = _export_workbook(state)
    scheme = workbook["Scheme Details - Save"]
    _assert_literal(scheme["F3"], "Total Package")
    assert scheme["X3"].value == dt.datetime(2026, 3, 1)
    assert scheme["X3"].data_type == "d"
    assert scheme["AG3"].value == 0.75 and scheme["AG3"].data_type == "n"
    assert scheme["AB3"].value is None
    members = workbook[MASTER_SHEET]
    _assert_literal(members["A3"], "Mohamed")
    _assert_literal(members["B3"], "Employee 001")
    _assert_literal(members["D3"], "01/03/1990")
    assert members["E3"].value == 1234.5 and members["E3"].data_type == "n"
    assert members["E4"].value is None
    assert members["B4"].value is None


if __name__ == "__main__":
    from tests.run_tests import main
    sys.exit(main(["--file", __file__]))
