"""Accidental Disability. Fields verbatim from QFieldMap('Accidental Disability').

Rules applied: cover type (Multiple / Age Bands / Cover in member data) gates the benefit
multiple; the multiple and the maximum cover use this product's documented caps.

2026-09-10 (Accidental Disability rows 153-159 pass): migrated Cover Type's dropdown off
hardcoded rules/validation_lists.py onto the parquet-backed rules/category_master_data.py,
same pattern as every other product this session. Confirmed via direct xlwings read that
Max_Multiple_AccDB=2.0 and Max_Cover_AccDB=5,000,000 match the pre-existing
CMD.benefit_multiple_max()/CMD.max_cover_cap() values exactly (no drift, hard error not soft/warn).
Added the TT-confirmed blank-category defaults that were previously completely missing on
this product: Benefit Multiple=2, Maximum Cover=5,000,000.

NOTE: cover_type_uses_multiple is kept sourced from rules/validation_lists.py (VL) rather
than category_master_data.py (CMD) — it's a pure predicate FUNCTION, not a data list/cap.
"""
from dataclasses import dataclass
from typing import Optional, List
from products.base import Product, FieldSpec
from products import rules
from rules import category_master_data as CMD
from core.coerce import as_num


@dataclass
class AccidentalDisabilityCategory:
    category_name: str = ""
    cover_type: str = "Multiple"
    benefit_multiple: Optional[float] = None
    maximum_cover: Optional[float] = None


FIELDS: List[FieldSpec] = [
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text", choices=CMD.options("COVER_TYPES_STD")),
    FieldSpec("benefit_multiple", "Benefit multiple", "Benefit structure", "num", numtype="float",
              enabled_when=rules.cover_type_uses_multiple, default=2.0),
    FieldSpec("maximum_cover", "Maximum cover", "Cover amounts", "num", numtype="float", default=5000000.0),
]


class AccidentalDisability(Product):
    code = "Accidental Disability"
    name = "Accidental Disability"
    fields = FIELDS

    def new(self):
        return AccidentalDisabilityCategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        return AccidentalDisabilityCategory(
            category_name=str(tile.get("category_name", "")),
            cover_type=str(f.get("cover_type", "Multiple") or "Multiple"),
            benefit_multiple=as_num(f.get("benefit_multiple"), as_int=False),
            maximum_cover=as_num(f.get("maximum_cover"), as_int=False),
        )

    def validate_fields(self, c, i):
        out = []
        out += rules.check_choice_fields(self.code, self.fields, c, i)
        out += rules.check_benefit_multiple(self.code, c, i, cover_type_attr="cover_type",
                                            maximum=CMD.benefit_multiple_max("Accidental Disability"))
        cap, soft = CMD.max_cover_cap("Accidental Disability")
        out += rules.check_amount(self.code, c, i, "maximum_cover", "Maximum cover", maximum=cap, soft=soft)
        return out


PRODUCT = AccidentalDisability()
