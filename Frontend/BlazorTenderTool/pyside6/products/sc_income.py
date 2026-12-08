"""Spouses & Children's Income Cover. Fields verbatim from the workbook.

Rules applied: cover type is "Cover in member data" only; NRA 55-65 or Custom; deferred age
shown-but-greyed until deferred retirals.

2026-09-10 (S&C Income Cover rows 171-182 pass): migrated Cover Type/NRA/Deferred Retirement
Age off hardcoded rules/validation_lists.py onto the parquet-backed
rules/category_master_data.py, same pattern as every other product this session.

Two data-quality issues found and fixed in the master workbook during this pass (both the
same class of casing drift already caught 4 times earlier this session):
  1. DropdownOptions!COVER_TYPES_SC's underlying cell value was already correct
     ('Cover in member data', confirmed directly via 'Input Lists'!$V$10 - Excel was simply
     RENDERING it as "Covers in member data" in a raw xlwings read, a display quirk, not the
     actual stored value). No fix needed here - confirmed a false alarm, not a bug.
  2. Fields!default for this product's cover_type WAS a real bug: 'Cover in Member Data'
     (capitalised) did not exactly match DropdownOptions!COVER_TYPES_SC's own choice
     ('Cover in member data', lowercase). Since cover_type is choices-constrained, this
     would have produced a false "Must be one of..." error the moment check_choice_fields()
     got wired in below. Fixed directly in the master workbook's Fields sheet.

Added the TT-confirmed blank-category defaults that were previously missing: NRA=65,
Deferred Retirement Age=70.
"""
from dataclasses import dataclass
from typing import Optional, List
from products.base import Product, FieldSpec
from products import rules
from rules import category_master_data as CMD
from core.coerce import as_bool, as_num

_COVER_IN_MEMBER_DATA = CMD.options("COVER_TYPES_SC")[0]  # the one and only valid choice


@dataclass
class SCIncomeCategory:
    category_name: str = ""
    cover_type: str = _COVER_IN_MEMBER_DATA
    include_conversion_option: bool = False
    nra: Optional[int] = None
    deferred_retirals: bool = False
    deferred_retirement_age: Optional[int] = None
    include_cover_to_continue: bool = False


FIELDS: List[FieldSpec] = [
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text", choices=CMD.options("COVER_TYPES_SC"),
              default=_COVER_IN_MEMBER_DATA),
    FieldSpec("include_conversion_option", "Include conversion option", "Additional selections", "bool"),
    FieldSpec("nra", "NRA", "NRA", "num", numtype="int", choices=CMD.nra_choices(), editable=True, default=65),
    FieldSpec("deferred_retirals", "Deferred retirals", "NRA", "bool"),
    FieldSpec("deferred_retirement_age", "Deferred retirement age", "NRA", "num", numtype="int",
              choices=CMD.options("DEFERRED_NRA_CHOICES"), enabled_when=lambda c: getattr(c, "deferred_retirals", False),
              default=70),
    FieldSpec("include_cover_to_continue", "Include cover to continue", "Additional selections", "bool"),
]


class SCIncome(Product):
    code = "Spouses & Children's Income Cover"
    name = "Spouses & Children's Income Cover"
    fields = FIELDS

    def new(self):
        return SCIncomeCategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        return SCIncomeCategory(
            category_name=str(tile.get("category_name", "")),
            cover_type=str(f.get("cover_type") or _COVER_IN_MEMBER_DATA),
            include_conversion_option=as_bool(f.get("include_conversion_option")),
            nra=as_num(f.get("nra"), as_int=True),
            deferred_retirals=as_bool(f.get("deferred_retirals")),
            deferred_retirement_age=as_num(f.get("deferred_retirement_age"), as_int=True),
            include_cover_to_continue=as_bool(f.get("include_cover_to_continue")),
        )

    def validate_fields(self, c, i):
        out = []
        out += rules.check_choice_fields(self.code, self.fields, c, i)
        out += rules.check_nra(self.code, c, i)
        out += rules.check_deferred(self.code, c, i)
        return out


PRODUCT = SCIncome()
