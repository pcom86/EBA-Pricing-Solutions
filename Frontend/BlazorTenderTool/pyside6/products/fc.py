"""Family Cover (FC). Fields verbatim from QFieldMap('FC'), including the child-band
rows (stored as O|Insured Spouse|n in the workbook) and the paid-up options.

2026-09-08 FIX (tender_tool_category_master.xlsx OpenItems #3 and #4):
  #3 — validate_fields()'s comment previously claimed "FC has no NRA." This was factually
      wrong: FCCategory.nra exists (default 65, NRA_CHOICES-backed dropdown, confirmed both
      in the dataclass and FIELDS list below) but the standalone rules.check_nra() call was
      simply missing. Added below. Composes correctly with the Item #1 fix to check_nra()/
      check_deferred() — if nra=="Custom", check_nra() accepts it as a valid selection with
      no numeric check, and check_deferred() already guards against comparing a Custom
      sentinel numerically (see products/rules.py's 2026-09-08 update).
  #4 — Only 3 of FC's 8 amount fields were validated (primary_insured_person, insured_spouse,
      parents_cover). Added the 5 child-band amounts (child_14_plus, child_6_13, child_2_5,
      child_under_2, child_stillborn) with the same positivity check. Also added
      maximum_no_of_spouses (must be in FC_MAX_SPOUSES) and family_unit (must be in
      FAMILY_UNITS) dropdown-compliance checks, neither of which existed before.

2026-09-30 (defaults audit): FC previously had ONLY nra=65 as a blank-category default -
every other field (deferred_retirement_age, maximum_no_of_spouses, family_unit, and all 8
per-life cover amounts) defaulted to None/'' despite the live TT's 'Category Inputs -
Default' sheet (rows 244-260) populating every one of them for a brand-new category. Added
all of them, sourced from rules/field_defaults.py rather than bare literals. Confirmed
every added default value sits within this file's own FC_AMOUNT_CAPS range (e.g.
primary_insured_person=20000 is within its (5000,100000) cap), so none of these newly
pre-filled values will immediately trip validate_fields() on a fresh category.
"""
from dataclasses import dataclass
from typing import Optional, List
from products.base import Product, FieldSpec
from products import rules
import rules.category_master_data as CMD
from rules import field_defaults as FD
from core.coerce import as_bool, as_num
from core.models import Issue

# Family Unit data-validation list, verbatim from the workbook (Input Lists!AF23:AF26).
FAMILY_UNITS = ["Member", "Member, Spouse & Child", "Member & Spouse", "Member & Child"]
# 2026-10-01 FIX: family_unit-driven field gating (UI-only) - which amount fields
# are enabled depends on which family members the selected Family Unit includes.
# "Member" alone enables only Primary Insured Person (neither set below matches it).
FAMILY_UNITS_WITH_SPOUSE = {"Member, Spouse & Child", "Member & Spouse"}
FAMILY_UNITS_WITH_CHILD = {"Member, Spouse & Child", "Member & Child"}

# Per-field (minimum, maximum) cover caps, verbatim from Assumptions!C412:C419 on the live TT.
FC_AMOUNT_CAPS = {
    "primary_insured_person": (5000, 100000),
    "insured_spouse":         (0,    100000),
    "child_14_plus":          (0,    100000),
    "child_6_13":              (0,     50000),
    "child_2_5":                (0,     20000),
    "child_under_2":            (0,     20000),
    "child_stillborn":          (0,     20000),
    "parents_cover":            (0,     12000),
}



@dataclass
class FCCategory:
    category_name: str = ""
    pensioner_category: bool = False
    deferred_retirals: bool = False
    deferred_retirement_age: Optional[int] = None
    nra: Optional[int] = None
    maximum_no_of_spouses: Optional[int] = None
    include_cover_to_continue: bool = False
    paid_up_benefits: bool = False
    death_paid_up_benefits: bool = False
    lsdb_paid_up_benefits: bool = False
    death_and_lsdb_paid_up_benefits: bool = False
    family_unit: str = ""
    primary_insured_person: Optional[float] = None
    insured_spouse: Optional[float] = None
    child_14_plus: Optional[float] = None
    child_6_13: Optional[float] = None
    child_2_5: Optional[float] = None
    child_under_2: Optional[float] = None
    child_stillborn: Optional[float] = None
    parents_cover: Optional[float] = None


FIELDS: List[FieldSpec] = [
    FieldSpec("pensioner_category", "Pensioner category", "Structure", "bool"),
    FieldSpec("deferred_retirals", "Deferred retirals", "NRA", "bool"),
    FieldSpec("deferred_retirement_age", "Deferred retirement age", "NRA", "num", numtype="int",
              choices=CMD.options("DEFERRED_NRA_CHOICES"), enabled_when=lambda c: getattr(c, "deferred_retirals", False),
              default=FD.default("FC", "deferred_retirement_age")),
    FieldSpec("nra", "NRA", "NRA", "num", numtype="int", default=65, choices=CMD.nra_choices(), editable=True),
    FieldSpec("maximum_no_of_spouses", "Maximum no. of spouses", "Structure", "num", numtype="int",
              choices=CMD.options("FC_MAX_SPOUSES"), default=FD.default("FC", "maximum_no_of_spouses")),
    FieldSpec("include_cover_to_continue", "Include cover to continue", "Structure", "bool"),
    FieldSpec("paid_up_benefits", "Paid-up benefits", "Paid-up", "bool"),
    FieldSpec("death_paid_up_benefits", "Death paid-up benefits", "Paid-up", "bool"),
    FieldSpec("lsdb_paid_up_benefits", "LSDB paid-up benefits", "Paid-up", "bool"),
    FieldSpec("death_and_lsdb_paid_up_benefits", "Death & LSDB paid-up benefits", "Paid-up", "bool"),
    FieldSpec("family_unit", "Family unit", "Structure", "text", choices=FAMILY_UNITS,
              default=FD.default("FC", "family_unit")),
    FieldSpec("primary_insured_person", "Primary insured person", "Cover amounts", "num", numtype="float",
              default=FD.default("FC", "primary_insured_person")),
    FieldSpec("insured_spouse", "Insured spouse", "Cover amounts", "num", numtype="float",
              enabled_when=lambda c: getattr(c, "family_unit", None) in FAMILY_UNITS_WITH_SPOUSE,
              default=FD.default("FC", "insured_spouse")),
    FieldSpec("child_14_plus", "Child 14+", "Cover amounts", "num", numtype="float",
              enabled_when=lambda c: getattr(c, "family_unit", None) in FAMILY_UNITS_WITH_CHILD,
              default=FD.default("FC", "child_14_plus")),
    FieldSpec("child_6_13", "Child 6–13", "Cover amounts", "num", numtype="float",
              enabled_when=lambda c: getattr(c, "family_unit", None) in FAMILY_UNITS_WITH_CHILD,
              default=FD.default("FC", "child_6_13")),
    FieldSpec("child_2_5", "Child 2–5", "Cover amounts", "num", numtype="float",
              enabled_when=lambda c: getattr(c, "family_unit", None) in FAMILY_UNITS_WITH_CHILD,
              default=FD.default("FC", "child_2_5")),
    FieldSpec("child_under_2", "Child under 2", "Cover amounts", "num", numtype="float",
              enabled_when=lambda c: getattr(c, "family_unit", None) in FAMILY_UNITS_WITH_CHILD,
              default=FD.default("FC", "child_under_2")),
    FieldSpec("child_stillborn", "Stillborn child", "Cover amounts", "num", numtype="float",
              enabled_when=lambda c: getattr(c, "family_unit", None) in FAMILY_UNITS_WITH_CHILD,
              default=FD.default("FC", "child_stillborn")),
    FieldSpec("parents_cover", "Parents cover", "Cover amounts", "num", numtype="float",
              default=FD.default("FC", "parents_cover")),
]


class FC(Product):
    code = "FC"
    name = "Family Cover"
    fields = FIELDS

    def new(self):
        return FCCategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        def n(k):
            return as_num(f.get(k), as_int=False)
        return FCCategory(
            category_name=str(tile.get("category_name", "")),
            pensioner_category=as_bool(f.get("pensioner_category")),
            deferred_retirals=as_bool(f.get("deferred_retirals")),
            deferred_retirement_age=as_num(f.get("deferred_retirement_age"), as_int=True),
            nra=as_num(f.get("nra"), as_int=True),
            maximum_no_of_spouses=as_num(f.get("maximum_no_of_spouses"), as_int=True),
            include_cover_to_continue=as_bool(f.get("include_cover_to_continue")),
            paid_up_benefits=as_bool(f.get("paid_up_benefits")),
            death_paid_up_benefits=as_bool(f.get("death_paid_up_benefits")),
            lsdb_paid_up_benefits=as_bool(f.get("lsdb_paid_up_benefits")),
            death_and_lsdb_paid_up_benefits=as_bool(f.get("death_and_lsdb_paid_up_benefits")),
            family_unit=str(f.get("family_unit", "") or ""),
            primary_insured_person=n("primary_insured_person"),
            insured_spouse=n("insured_spouse"),
            child_14_plus=n("child_14_plus"),
            child_6_13=n("child_6_13"),
            child_2_5=n("child_2_5"),
            child_under_2=n("child_under_2"),
            child_stillborn=n("child_stillborn"),
            parents_cover=n("parents_cover"),
        )

    def validate_fields(self, c, i):
        out = []

        # 2026-09-08 FIX (#3): FC does have an NRA field — was never checked before.
        out += rules.check_nra(self.code, c, i)
        out += rules.check_deferred(self.code, c, i)

        # 2026-09-08 FIX (#4): all 8 amount fields now validated (was only 3 of 8).
        for attr, label in [
            ("primary_insured_person", "Primary insured person"),
            ("insured_spouse", "Insured spouse"),
            ("child_14_plus", "Child 14+"),
            ("child_6_13", "Child 6-13"),
            ("child_2_5", "Child 2-5"),
            ("child_under_2", "Child under 2"),
            ("child_stillborn", "Stillborn child"),
        ]:
            mn, mx = FC_AMOUNT_CAPS[attr]
            out += rules.check_amount(self.code, c, i, attr, label, minimum=mn, maximum=mx)
        # 2026-09-30 (defaults audit): parents_cover is handled separately with
        # floor_inclusive=True - TT-confirmed via 'Family Cover - Benefits'!C11's live
        # Data Validation (Type=1 whole number, Formula1=0 -> INCLUSIVE minimum, no
        # conditional-formatting error flag on a value of 0). The TT's own default for a
        # fresh category IS 0 (not offering parents cover), so the exclusive floor used by
        # every other amount field here would have immediately flagged every brand-new FC
        # category as invalid the moment its correct TT default was pre-filled.
        mn, mx = FC_AMOUNT_CAPS["parents_cover"]
        out += rules.check_amount(self.code, c, i, "parents_cover", "Parents cover",
                                  minimum=mn, maximum=mx, floor_inclusive=True)

        # 2026-09-08 FIX (#4): maximum_no_of_spouses dropdown-compliance (was unchecked).
        mns = getattr(c, "maximum_no_of_spouses", None)
        if mns is not None and str(int(mns)) not in CMD.options("FC_MAX_SPOUSES"):
            out.append(Issue(self.code, "maximum_no_of_spouses", i,
                             f"Maximum no. of spouses must be one of: {', '.join(CMD.options('FC_MAX_SPOUSES'))}."))

        # 2026-09-08 FIX (#4): family_unit dropdown-compliance (was unchecked).
        fu = (getattr(c, "family_unit", "") or "").strip()
        if fu and fu not in FAMILY_UNITS:
            out.append(Issue(self.code, "family_unit", i,
                             f"Family unit must be one of: {', '.join(FAMILY_UNITS)}."))

        return out


PRODUCT = FC()
