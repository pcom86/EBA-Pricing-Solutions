"""Spouse - GLA. Fields verbatim from QFieldMap('Spouse - GLA').

Rules applied: cover type gates the benefit multiple (0-2), maximum cover capped at
2,000,000, NRA 55-65 or Custom, deferred age shown-but-greyed until deferred retirals,
CTC definition shown-but-greyed until the conversion option is on.

2026-09-10 (Spouse - GLA rows 96-111 pass): migrated every dropdown/cap off hardcoded
rules/validation_lists.py constants onto the parquet-backed rules/category_master_data.py,
same pattern as GLA/LSDB/CI. Confirmed via direct xlwings read that SP_GLA_Max_Multiple=2.0
and SP_GLA_Max_Cover=2,000,000 match the pre-existing CMD.benefit_multiple_max()/CMD.max_cover_cap()
values exactly (no drift), and that CTC Definition's dropdown source
(Assumptions!F222:F224) is the same range as GLA's, already confirmed matching CTC_DEFS. No
variant split exists for this product (single field list). Added the TT-confirmed
blank-category defaults that were previously missing (same class of false "needs attention"
gap fixed in GLA/LSDB/CI): NRA=65, Deferred Retirement Age=70, CTC Definition="Other
disability".

NOTE (business-confirmed, 2026-09-10): use_sp_member_data is a per-category grid field here
but is NOT currently read by dataio/ctr_export.py or anywhere else in the codebase - the
CatInput-Save "Use SP member data?" column (62) is instead computed live from
_sheet_has_data(quote, "Member Data - SP"), independent of this field. Left as-is per
business direction (believed to be consumed on the Member Data tab); not wired to anything
new in this pass.
"""
from dataclasses import dataclass
from typing import Optional, List
from products.base import Product, FieldSpec
from products import rules
from rules import category_master_data as CMD
from core.coerce import as_bool, as_num


@dataclass
class SpouseGLACategory:
    category_name: str = ""
    use_sp_member_data: bool = False
    cover_type: str = "Multiple"
    benefit_multiple: Optional[float] = None
    maximum_cover: Optional[float] = None
    nra: Optional[int] = None
    deferred_retirals: bool = False
    deferred_retirement_age: Optional[int] = None
    include_conversion_option: bool = False
    include_cover_to_continue: bool = False
    ctc_definition: str = ""


FIELDS: List[FieldSpec] = [
    FieldSpec("use_sp_member_data", "Use SP member data?", "Structure", "bool"),
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text", choices=CMD.options("COVER_TYPES_STD")),
    FieldSpec("benefit_multiple", "Benefit multiple", "Benefit structure", "num", numtype="float",
              enabled_when=rules.cover_type_uses_multiple, default=2.0),
    FieldSpec("maximum_cover", "Maximum cover", "Cover amounts", "num", numtype="float", default=2000000.0),
    FieldSpec("nra", "NRA", "NRA", "num", numtype="int", choices=CMD.nra_choices(), editable=True, default=65),
    FieldSpec("deferred_retirals", "Deferred retirals", "NRA", "bool"),
    FieldSpec("deferred_retirement_age", "Deferred retirement age", "NRA", "num", numtype="int",
              choices=CMD.options("DEFERRED_NRA_CHOICES"), enabled_when=lambda c: getattr(c, "deferred_retirals", False),
              default=70),
    FieldSpec("include_conversion_option", "Include conversion option", "Additional selections", "bool"),
    FieldSpec("include_cover_to_continue", "Include cover to continue", "Additional selections", "bool"),
    FieldSpec("ctc_definition", "CTC definition", "Additional selections", "text",
              choices=CMD.options("CTC_DEFS"), enabled_when=lambda c: getattr(c, "include_conversion_option", False),
              default="Other disability"),
]


class SpouseGLA(Product):
    code = "Spouse - GLA"
    name = "Spouse — GLA"
    fields = FIELDS

    def new(self):
        return SpouseGLACategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        return SpouseGLACategory(
            category_name=str(tile.get("category_name", "")),
            use_sp_member_data=as_bool(f.get("use_sp_member_data")),
            cover_type=str(f.get("cover_type", "Multiple") or "Multiple"),
            benefit_multiple=as_num(f.get("benefit_multiple"), as_int=False),
            maximum_cover=as_num(f.get("maximum_cover"), as_int=False),
            nra=as_num(f.get("nra"), as_int=True),
            deferred_retirals=as_bool(f.get("deferred_retirals")),
            deferred_retirement_age=as_num(f.get("deferred_retirement_age"), as_int=True),
            include_conversion_option=as_bool(f.get("include_conversion_option")),
            include_cover_to_continue=as_bool(f.get("include_cover_to_continue")),
            ctc_definition=str(f.get("ctc_definition", "") or ""),
        )

    def validate_fields(self, c, i):
        out = []
        out += rules.check_choice_fields(self.code, self.fields, c, i)
        out += rules.check_benefit_multiple(self.code, c, i, cover_type_attr="cover_type",
                                            maximum=CMD.benefit_multiple_max("Spouse - GLA"))
        cap, soft = CMD.max_cover_cap("Spouse - GLA")
        out += rules.check_amount(self.code, c, i, "maximum_cover", "Maximum cover", maximum=cap, soft=soft)
        out += rules.check_nra(self.code, c, i)
        out += rules.check_deferred(self.code, c, i)
        return out


PRODUCT = SpouseGLA()
