"""Pure-Python tests for product selection, variants and benefit reveal.

Runs with plain `python test_selection_variants.py` or under `pytest`. Imports no Qt,
so it verifies the whole product/selection/validation layer without launching a window
(the same 'testable without the GUI' guarantee the README makes)."""
import sys as _sys, os as _os
import _support

import json

import products
from core.selection import Selection, ON
from dataio.importer import import_tender_json, SAMPLE_JSON
from rules.validation import validate_scheme, validate_products
from products.education import EducationCategory, EAC, GUARDIAN


def test_registry_swaps_in_education():
    codes = [p.code for p in products.PRODUCTS]
    assert len(products.PRODUCTS) == 15
    assert "Education" in codes and "Educate a Child" not in codes


def test_alias_routing():
    p1, v1 = products.resolve("Educate a Child")
    p2, v2 = products.resolve("Education Guardian")
    assert (p1.code, v1) == ("Education", EAC)
    assert (p2.code, v2) == ("Education", GUARDIAN)


def test_variants_and_basis():
    lsdb = products.get("LSDB")
    edu = products.get("Education")
    assert [v.key for v in lsdb.variants] == ["standalone", "accelerator"]
    assert edu.basis_for(EAC) == "Multiple"
    assert edu.basis_for(GUARDIAN) == "Guardian"
    # per the workbook the field LIST is identical across LSDB variants
    assert len(lsdb.grid_rows("standalone")) == len(lsdb.grid_rows("accelerator"))


def test_benefit_reveal():
    edu = products.get("Education")
    # deferred age is now always shown (not hidden) but greyed until deferred retirals is on:
    # it stays in visible_rows, and its enabled_when flips with the controlling flag.
    rows_off = [s.key for s in edu.visible_rows(EducationCategory(deferred_retirals=False), EAC)]
    assert "deferred_retirement_age" in rows_off
    spec = next(f for f in edu.fields if f.key == "deferred_retirement_age")
    assert spec.is_enabled(EducationCategory(deferred_retirals=False)) is False
    assert spec.is_enabled(EducationCategory(deferred_retirals=True)) is True
    # Guardian truly hides benefit multiple + maximum cover (variant restriction)
    guardian_keys = [s.key for s in edu.grid_rows(GUARDIAN)]
    assert "benefit_multiple" not in guardian_keys and "maximum_cover" not in guardian_keys
    eac_keys = [s.key for s in edu.grid_rows(EAC)]
    assert "benefit_multiple" in eac_keys and "maximum_cover" in eac_keys


def test_selection_model():
    sel = Selection.all_off()
    assert sel.selected() == []
    sel.turn_on("GLA")
    sel.turn_on("LSDB", "accelerator")
    sel.turn_on("Education", "guardian")
    assert sel.variant("GLA") == ON
    assert sel.variant("LSDB") == "accelerator"
    assert sel.variant("Education") == "guardian"
    assert [p.code for p in sel.selected()] == ["GLA", "LSDB", "Education"]
    sel.turn_off("LSDB")
    assert not sel.is_on("LSDB")


def test_importer_routes_and_stamps_variants():
    from dataio.importer import import_tender_json, apply_to_state
    from core.app_state import SchemeState
    doc = {
        "tender_metadata": {"broker": {"company": "Marsh"}, "renewal_date": "2026-04-01"},
        "client": {"name": "Acme", "country": "United Kingdom"},
        "category_tiles": [
            {"tile_id": "T1", "category_name": "Staff", "product": "Education Guardian",
             "fields": {"benefit_multiple": 2, "maximum_cover": 100000, "nra": 65}},
            {"tile_id": "T2", "category_name": "Execs", "product": "LSDB", "lsdb_type": "Accelerator",
             "fields": {"benefit_multiple": 3, "maximum_cover_amount": 500000, "nra": 60}},
        ],
    }
    st = SchemeState(); apply_to_state(st, import_tender_json(json.dumps(doc)))
    q = st.quotes[0]
    assert [c.name for c in st.categories.items] == ["Staff", "Execs"]
    assert q.is_allocated("Education", 1000) and q.variant_of("Education") == GUARDIAN
    assert q.is_allocated("LSDB", 1001) and q.variant_of("LSDB") == "accelerator"
    assert getattr(q.benefit("Education", 1000), "basis", None) == "Guardian"


def test_data_validation_rules():
    """Per-product rules from data_validation_rules_per_product.docx: dropdown lists,
    numeric caps, and shown-but-greyed dependencies (enabled_when)."""
    from rules import category_master_data as CMD

    def make(code, **kw):
        p = products.get(code); c = p.new_for(None)
        for k, v in kw.items():
            setattr(c, k, v)
        return p, c

    def sev(iss):
        return [(x.field, x.severity) for x in iss]

    def spec(p, key):
        return next(f for f in p.fields if f.key == key)

    # choices are wired
    assert spec(products.get("GLA"), "include_orb").choices == CMD.options("INCLUDE_ORB")
    assert spec(products.get("LSDB"), "definition_of_disability").choices == CMD.options("DISABILITY_DEFS")
    assert spec(products.get("CI"), "product_option").choices == CMD.options("CI_PRODUCT_OPTIONS")
    assert spec(products.get("FC"), "maximum_no_of_spouses").choices == CMD.options("FC_MAX_SPOUSES")

    # benefit-multiple per-product maxima
    p, c = make("GLA", cover_type="Multiple", benefit_multiple=12.0, nra=60)
    assert ("benefit_multiple", "error") in sev(p.validate_fields(c, 0))
    p, c = make("CI", product_option="Core", cover_type="Multiple", benefit_multiple=4.0, nra=60)
    assert ("benefit_multiple", "error") in sev(p.validate_fields(c, 0))   # CI max 3

    # cover caps: LSDB soft (warn), Spouse hard (error), CI depends on product option
    p, c = make("LSDB", cover_type="Multiple", benefit_multiple=1.0, maximum_cover_amount=9_000_000, nra=60)
    s = sev(p.validate_fields(c, 0))
    assert ("maximum_cover_amount", "warn") in s and ("maximum_cover_amount", "error") not in s
    p, c = make("Spouse - LSDB", cover_type="Multiple", benefit_multiple=1.0, maximum_cover=2_000_000, nra=60)
    assert ("maximum_cover", "error") in sev(p.validate_fields(c, 0))       # cap 1m
    p, c = make("CI", product_option="Core", cover_type="Multiple", benefit_multiple=1.0,
                maximum_cover_amount=2_000_000, nra=60)
    assert ("maximum_cover_amount", "error") in sev(p.validate_fields(c, 0))  # Core cap 1.75m

    # dependencies (enabled_when): shown but greyed until the controlling field is set
    p, c = make("GLA", cover_type="Age Bands(Cover in Member data)")
    assert spec(p, "benefit_multiple").is_enabled(c) is False
    c.cover_type = "Multiple"
    assert spec(p, "benefit_multiple").is_enabled(c) is True
    p, c = make("CI", product_option="Cancer_Protect")
    assert spec(p, "include_conversion_option").is_enabled(c) is False       # Cancer_Protect blocks it
    p, c = make("GLA", include_conversion_option=False)
    assert spec(p, "ctc_definition").is_enabled(c) is False
    p, c = make("GLA", deferred_retirals=False)
    assert spec(p, "deferred_retirement_age").is_enabled(c) is False

    # deferred age tops out at 99
    p, c = make("GLA", nra=60, deferred_retirals=True, deferred_retirement_age=100)
    assert ("deferred_retirement_age", "error") in sev(p.validate_fields(c, 0))


def test_no_regression_on_sample():
    from dataio.importer import import_tender_json, apply_to_state, SAMPLE_JSON
    from core.app_state import SchemeState
    st = SchemeState(); apply_to_state(st, import_tender_json(SAMPLE_JSON))
    assert st.categories.count == 3
    codes = {p.code for p in st.quotes[0].selection.selected()}
    assert {"GLA", "LSDB", "GIP", "FC"}.issubset(codes)



if __name__ == "__main__":
    fns = [v for k, v in sorted(globals().items()) if k.startswith("test_")]
    for fn in fns:
        fn(); print("PASS", fn.__name__)
    print(f"\n{len(fns)} tests passed")
