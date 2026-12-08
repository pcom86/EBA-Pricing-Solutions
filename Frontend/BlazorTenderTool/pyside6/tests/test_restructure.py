"""Pure-core tests for the restructured model: shared categories, the product x category
allocation matrix, per-quote benefits, quote porting, and the Tender-Summary census checks."""
import sys as _sys, os as _os
import _support

from datetime import date

import products
from core.categories import CategorySet
from core.constants import FIRST_CATEGORY_CODE, MAX_CATEGORIES
from core.quote import Quote
from core.app_state import SchemeState
from rules.member_data import MemberRow, validate_census, AGE_MIN, AGE_MAX, SAL_MIN
from rules.validation import validate_quote

P = lambda c, m: print(("PASS " if c else "FAIL ") + m)

# 1. category spine
cs = CategorySet.of("A", "B")
P(cs.codes() == [1000, 1001], f"codes start at {FIRST_CATEGORY_CODE}")
big = CategorySet()
for _ in range(MAX_CATEGORIES + 3): big.add()
P(big.count == MAX_CATEGORIES, f"capped at {MAX_CATEGORIES}")

# 2. allocation drives scope + variant inline
q = Quote()
P(q.selection.selected() == [], "nothing in scope before a tick")
q.set_variant("LSDB", "accelerator")
q.set_allocated("LSDB", 1001, True)
P(q.selection.is_on("LSDB") and q.selection.variant("LSDB") == "accelerator", "tick puts LSDB in scope with variant")
P(getattr(q.benefit("LSDB", 1001), "variant", None) == "accelerator", "benefit cell carries the variant")
q.set_allocated("LSDB", 1001, False)
P(not q.selection.is_on("LSDB"), "unticking last cell removes it from scope")

# 3. category count via state
st = SchemeState()
st.set_category_count(5); P(st.categories.count == 5, "set_category_count grows")
st.set_category_count(2); P(st.categories.count == 2, "set_category_count shrinks + prunes")

# 4. quote porting: benefits from one, members from another (or none)
st = SchemeState()
for n in ("All", "Exec"): st.add_category(n)
q1 = st.active_quote()
q1.set_allocated("GLA", 1000, True); q1.scheme_codes["GLA"] = "G1"
q1.members = [MemberRow(name="A", member_id="1", gender="M", dob="15/06/1980", salary=52000, status="A")]
q2 = st.add_quote_ported(ben_from=q1, mem_from=None)
P(q2.is_allocated("GLA", 1000) and q2.scheme_codes.get("GLA") == "G1", "ported benefit structure from q1")
P(all(v == [] for v in q2.members.values()), "member data started empty")
q2.set_allocated("GLA", 1000, False)
P(q1.is_allocated("GLA", 1000), "porting is an independent copy")
q3 = st.add_quote_ported(ben_from=None, mem_from=q1)
P(q3.selection.selected() == [] and len(q3.members) == 1, "ported members only, benefits fresh")

# 5. census checks (ported Tender Summary validator)
calc = date(2026, 4, 1)
rows = [
    MemberRow(name="Good", member_id="1", gender="M", dob="15/06/1980", salary=52000, status="A", gla_cat=1000),
    MemberRow(name="Bad", member_id="2", gender="X", dob="notadate", salary=50, status="Q", gla_cat=1234),
    MemberRow(name="Kid", member_id="3", gender="F", dob="01/01/2020", salary=40000, status="A"),
    MemberRow(),  # blank scratch row
    MemberRow(name="Good", member_id="1", gender="M", dob="15/06/1980", salary=52000, status="A"),  # exact dup of row 0
]
iss = validate_census(rows, calc)
has = lambda f, n: any(i.field == f and n in i.message.lower() for i in iss)
P(has("gender", "m or f"), "gender check")
P(has("dob", "invalid"), "DOB invalid check")
P(has("salary", "below minimum"), f"salary < {SAL_MIN:g} check")
P(has("status", "a, db, p, ih or s"), "status check")
P(has("gla_cat", "1000-1019"), "category range check")
P(has("dob", "below minimum"), f"age < {AGE_MIN} check (child)")
P(rows[0].is_blank() is False and rows[3].is_blank() is True, "blank row detected")
P(all(i.index != 3 for i in iss), "blank scratch row produces no issues")
P(rows[4].master_flag == "DUPLICATE", "exact duplicate flagged on master flag")
P("appears 2 times" in rows[4].comment, "duplicate comment written")
P(rows[1].comment != "", "bad row has a comment")

# sticky Allow suppresses the investigate
rows2 = [MemberRow(name="Old", member_id="9", gender="M", dob="01/01/1900", salary=52000, status="A", dob_flag="Allow")]
validate_census(rows2, calc)
P(rows2[0].dob_flag == "Allow", "sticky Allow keeps the DOB flag as Allow")

# 6. live validation excludes census; full includes it
q = Quote(); q.set_allocated("GLA", 1000, True)
g = q.benefit("GLA", 1000); g.benefit_multiple = 3; g.nra = 65
from rules.member_data import MASTER_SHEET
q.members[MASTER_SHEET] = rows
from core.models import SchemeInputs
s = SchemeInputs(scheme_name="X", broker="Y", country="UK", commencement=calc, calc_date=calc)
live = validate_quote(s, cs, q, include_members=False)
full = validate_quote(s, cs, q, include_members=True)
P(not any(i.area == "members" for i in live), "live validation skips the census")
P(any(i.area == "members" for i in full), "full validation includes the census")

print("\nrestructure + census checks done")


def _test_json_import():
    from dataio.importer import import_tender_json, apply_to_state, SAMPLE_JSON
    st2 = SchemeState(); apply_to_state(st2, import_tender_json(SAMPLE_JSON))
    q = st2.quotes[0]
    assert [c.name for c in st2.categories.items] == ["Category A", "Category B", "Other members"]
    assert q.is_allocated("GLA", 1000) and q.is_allocated("LSDB", 1000) and not q.is_allocated("GIP", 1000)
    assert q.is_allocated("GIP", 1001) and not q.is_allocated("LSDB", 1001)
    assert q.variant_of("LSDB") == "accelerator"
    assert getattr(q.benefit("GLA", 1001), "nra", None) == 65
    assert getattr(q.benefit("GLA", 1000), "nra", None) == 63
    assert len(st2.quotes) == 2 and st2.summary["assumptions_applied"]
    print("PASS JSON import populates categories, allocation, variants, per-category fields, quotes, summary")

_test_json_import()


def _test_ctr_layout(directory):
    import os, openpyxl
    import dataio.ctr_catinput_layout as L
    import benefits.benefit_details as BD
    from dataio.ctr_export import export_ctr
    from core.categories import CategorySet
    st = SchemeState(); st.categories = CategorySet.of("A", "B")   # codes 1000 (row 4), 1001 (row 5)
    q = st.active_quote(); q.set_variant("LSDB", "accelerator")
    q.set_allocated("GLA", 1000, True); q.benefit("GLA", 1000).benefit_multiple = 3; q.benefit("GLA", 1000).nra = 63
    q.set_allocated("LSDB", 1000, True); q.benefit("LSDB", 1000).benefit_multiple = 3
    q.set_allocated("GLA", 1001, True); q.benefit("GLA", 1001).nra = 65
    # GIP on category B (1001) with rich benefit-editor data -> must appear in the GIP block
    q.set_allocated("GIP", 1001, True)
    g = BD.GIPTIPBenefit()
    g.initial.layers[0].pct = 0.6; g.initial.layers[0].threshold = 500000.0
    g.initial.overall_maximum = 250000.0
    q.benefit_details.setdefault("GIP", {})[1001] = g
    # Extended FC on category A (1000) with an age-band table -> must encode to text
    q.set_allocated("Extended Family Cover", 1000, True)
    x = BD.ExtFCBenefit(); x.parent_bands = [BD.AgeBand(30, 64, 10000.0), BD.AgeBand(65, 74, 15000.0)]
    q.benefit_details.setdefault("Extended Family Cover", {})[1000] = x

    p = os.path.join(directory, "ctr_layout_test.xlsx"); export_ctr(st, q, p)
    w = openpyxl.load_workbook(p)
    assert "CatInput-Save" in w.sheetnames, "sheet must be named CatInput-Save"
    ci = w["CatInput-Save"]
    # headers match the baked layout verbatim
    assert all(ci.cell(3, c).value == L.ROW3[c] for c in L.ROW3), "row3 header mismatch"
    assert all(ci.cell(2, c).value == L.ROW2[c] for c in L.ROW2), "row2 header mismatch"
    # categories as rows, presence + per-category flat fields
    assert ci.cell(4, 1).value == 1 and ci.cell(5, 1).value == 2
    assert ci.cell(4, 2).value == "Yes" and ci.cell(5, 3).value == "No"      # GLA on A; LSDB off B
    assert ci.cell(4, 19).value == 1000 and ci.cell(5, 19).value == 1001     # GLA Category Flag
    assert ci.cell(4, 24).value == 63 and ci.cell(5, 24).value == 65         # GLA NRA per category
    assert ci.cell(4, 35).value == 3                                          # LSDB-Accel Benefit Multiple (active)
    # variant clear-opposite: the Accelerator block carries the name; the Standalone block's
    # name is blanked (LSDB is allocated to A as Accelerator); its other cells still default.
    assert ci.cell(4, 32).value == "A"                                        # Accelerator block name present
    assert ci.cell(4, 76).value in (None, "")                                 # Standalone block name blanked
    assert ci.cell(4, 78).value == "Multiple"                                 # Standalone Cover Type default
    assert ci.cell(4, 79).value == 2                                          # Standalone Benefit Multiple template default (was 0)
    # GIP benefit-editor data (benefit_details) lands in the GIP block on row 5 (cat 1001):
    assert ci.cell(5, 169).value == 0.6                                       # Benefit Perc 1 <- initial.layers[0].pct
    assert ci.cell(5, 170).value == 500000                                    # Benefit Layer 1 <- initial.layers[0].threshold
    assert ci.cell(5, 179).value == 250000                                    # Overall Maximum <- initial.overall_maximum
    assert ci.cell(5, 240).value == "N/A"                                     # Waiver % specified default
    # a category WITHOUT GIP still gets the template GIP default (no empty cells):
    assert ci.cell(4, 169).value == 0.75                                      # default initial layer-1 pct
    # Extended FC age-band table encoded to text on row 4 (cat 1000):
    assert ci.cell(4, 251).value == "30, 64, 10000; 65, 74, 15000"            # Table Detail Parents
    print("PASS CTR CatInput-Save: headers, presence, per-category fields, variant clear-opposite,")
    print("     GIP benefit_details wiring, template defaults, and age-band encoding")

def _test_ctr_row1(directory):
    import os, openpyxl
    from dataio.ctr_export import export_ctr
    from core.categories import CategorySet
    from rules.member_data import MemberRow, MASTER_SHEET
    st = SchemeState(); st.categories = CategorySet.of("A", "B", "C")
    q = st.active_quote()
    q.premium_refund.enabled = True
    q.premium_refund.pro_loading = 0.025
    q.premium_refund.applies["GLA"] = True; q.premium_refund.applies["GIP"] = True
    # Family Unit now comes from the first allocated FC category (FC page), not a Setup field
    q.set_allocated("FC", 1000, True)
    q.benefit("FC", 1000).family_unit = "Member & Spouse"
    q.members[MASTER_SHEET] = [MemberRow(name="A", gender="M", dob="01/01/1980", salary=50000, status="A")]
    q.members["Member Data - GLA"] = [MemberRow(name="A", gender="M", dob="01/01/1980", salary=50000, status="A")]
    p = os.path.join(directory, "ctr_row1.xlsx"); export_ctr(st, q, p)
    ci = openpyxl.load_workbook(p)["CatInput-Save"]
    checks = {8: 3, 12: "Yes", 20: "Yes", 21: 0.025, 22: "Yes", 23: "No", 24: "No",
              25: "Yes", 26: "No", 27: "No", 62: "No", 148: "Member & Spouse"}
    for c, exp in checks.items():
        got = ci.cell(1, c).value
        assert got == exp, f"row1 col {c}: got {got!r}, expected {exp!r}"
    print("PASS CTR row 1: number of categories, individual-member-sheet flag, PRO block,")
    print("     SP-sheet flag, and family unit")

def _test_isolated_ctr_workbooks():
    import tempfile
    from pathlib import Path

    with tempfile.TemporaryDirectory() as simulated_temp:
        root = Path(simulated_temp)
        sentinels = {
            "ctr_layout_test.xlsx": b"existing layout",
            "ctr_row1.xlsx": b"existing row",
        }
        for name, contents in sentinels.items():
            (root / name).write_bytes(contents)
        previous_tempdir = tempfile.tempdir
        try:
            tempfile.tempdir = simulated_temp
            with tempfile.TemporaryDirectory() as output:
                _test_ctr_layout(output)
                _test_ctr_row1(output)
            for name, contents in sentinels.items():
                assert (root / name).read_bytes() == contents
            assert {p.name for p in root.iterdir()} == set(sentinels)
        finally:
            tempfile.tempdir = previous_tempdir


_test_isolated_ctr_workbooks()
