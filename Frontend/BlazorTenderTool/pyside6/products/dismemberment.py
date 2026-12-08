"""Dismemberment. Fields verbatim from QFieldMap('Dismemberment').

Rules applied: cover type (Multiple / Age Bands / Cover in member data) gates the benefit
multiple; the multiple and the maximum cover use this product's documented caps.

2026-09-10 (Dismemberment rows 162-168 pass): migrated Cover Type's dropdown off hardcoded
rules/validation_lists.py onto the parquet-backed rules/category_master_data.py, same
pattern as every other product this session. Confirmed via direct xlwings read that
Max_Multiple_Dismem=5.0 and Max_Cover_Dismem=5,000,000 match the pre-existing
CMD.benefit_multiple_max()/CMD.max_cover_cap() values exactly (no drift, hard error not soft/warn).
Added the TT-confirmed blank-category defaults that were previously completely missing on
this product: Benefit Multiple=2, Maximum Cover=5,000,000.

2026-09-30 CORRECTION (defaults audit): the Benefit Multiple default above was recorded as
5.0 in the 2026-09-10 pass, but re-verification directly against 'Category Inputs -
Default'!D167 in Combined Tech Tool_latest_aug_26.xlsb found the cell's actual formula is a
plain literal "=2" (confirmed identical across all 5 visible category columns C-G, rows
162-168), not 5 - and no named range (e.g. Max_Multiple_Dismem, which is the separate
VALIDATION CAP at Assumptions!$C$403, already correctly sourced via
CMD.benefit_multiple_max()) suggests 5 either. The 2026-09-10 docstring's claim of a
direct xlwings confirmation for this specific value could not be reproduced; corrected to
2.0 per this session's direct re-check. Value now sourced from rules/field_defaults.py
(shared/master-data/category/field_defaults.parquet) rather than a bare literal, so any future
correction is a one-line parquet edit instead of a code change.

NOTE: cover_type_uses_multiple is kept sourced from rules/validation_lists.py (VL) rather
than category_master_data.py (CMD) — it's a pure predicate FUNCTION, not a data list/cap.
"""
from dataclasses import dataclass
from typing import Optional, List
from products.base import Product, FieldSpec
from products import rules
from rules import category_master_data as CMD
from rules import field_defaults as FD
from core.coerce import as_num


@dataclass
class DismembermentCategory:
    category_name: str = ""
    cover_type: str = "Multiple"
    benefit_multiple: Optional[float] = None
    maximum_cover: Optional[float] = None


FIELDS: List[FieldSpec] = [
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text", choices=CMD.options("COVER_TYPES_STD")),
    FieldSpec("benefit_multiple", "Benefit multiple", "Benefit structure", "num", numtype="float",
              enabled_when=rules.cover_type_uses_multiple,
              default=FD.default("Dismemberment", "benefit_multiple")),
    FieldSpec("maximum_cover", "Maximum cover", "Cover amounts", "num", numtype="float", default=5000000.0),
]


class Dismemberment(Product):
    code = "Dismemberment"
    name = "Dismemberment"
    fields = FIELDS

    def new(self):
        return DismembermentCategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        return DismembermentCategory(
            category_name=str(tile.get("category_name", "")),
            cover_type=str(f.get("cover_type", "Multiple") or "Multiple"),
            benefit_multiple=as_num(f.get("benefit_multiple"), as_int=False),
            maximum_cover=as_num(f.get("maximum_cover"), as_int=False),
        )

    def validate_fields(self, c, i):
        out = []
        out += rules.check_choice_fields(self.code, self.fields, c, i)
        out += rules.check_benefit_multiple(self.code, c, i, cover_type_attr="cover_type",
                                            maximum=CMD.benefit_multiple_max("Dismemberment"))
        cap, soft = CMD.max_cover_cap("Dismemberment")
        out += rules.check_amount(self.code, c, i, "maximum_cover", "Maximum cover", maximum=cap, soft=soft)
        return out


PRODUCT = Dismemberment()
