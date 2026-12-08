"""Group Life Assurance. EVERYTHING GLA lives here: its fields, its parsing, and its
validation rules. Shared numeric bounds come from products/rules.py so they match the
other products; GLA-specific structure stays here."""
from dataclasses import dataclass
from typing import Optional, List

from products.base import Product, FieldSpec
from products import rules
from rules import category_master_data as CMD
from core.coerce import as_bool, as_num


@dataclass
class GLACategory:
    category_name: str = ""
    pensioner_category: bool = False
    cover_type: str = "Multiple"
    benefit_multiple: Optional[float] = None
    cover_net_of_tax: bool = False
    include_orb: str = "No"
    nra: Optional[int] = None
    deferred_retirals: bool = False
    deferred_retirement_age: Optional[int] = None
    include_conversion_option: bool = False
    conversion_option_structure: str = ""
    include_waiver: bool = False
    include_cover_to_continue: bool = False
    ctc_definition: str = ""


FIELDS: List[FieldSpec] = [
    FieldSpec("pensioner_category", "Pensioner category", "Benefit structure", "bool"),
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text", choices=CMD.options("COVER_TYPES_STD")),
    FieldSpec("benefit_multiple", "Benefit multiple", "Benefit structure", "num", numtype="float",
              enabled_when=rules.cover_type_uses_multiple, default=3.0),
    FieldSpec("cover_net_of_tax", "Cover net of tax", "Benefit structure", "bool"),
    FieldSpec("include_orb", "Include ORB", "Benefit structure", "text", choices=CMD.options("INCLUDE_ORB")),
    FieldSpec("nra", "NRA", "NRA", "num", numtype="int", choices=CMD.nra_choices(), editable=True, default=65),
    FieldSpec("deferred_retirals", "Deferred retirals", "NRA", "bool"),
    FieldSpec("deferred_retirement_age", "Deferred retirement age", "NRA", "num", numtype="int",
              choices=CMD.options("DEFERRED_NRA_CHOICES"), enabled_when=lambda c: getattr(c, "deferred_retirals", False),
              default=70),
    FieldSpec("include_conversion_option", "Include conversion option", "Additional selections", "bool"),
    FieldSpec("conversion_option_structure", "Conversion option structure", "Additional selections", "text",
              choices=CMD.options("CONVERSION_STRUCTURES"), enabled_when=lambda c: getattr(c, "include_conversion_option", False),
              default="Retirement and Withdrawal"),
    FieldSpec("include_waiver", "Include waiver", "Additional selections", "bool"),
    FieldSpec("include_cover_to_continue", "Include cover to continue", "Additional selections", "bool"),
    FieldSpec("ctc_definition", "CTC definition", "Additional selections", "text",
              choices=CMD.options("CTC_DEFS"), enabled_when=lambda c: getattr(c, "include_conversion_option", False),
              default="Other disability"),
]


class GLA(Product):
    code = "GLA"
    name = "Group Life Assurance"
    fields = FIELDS

    def new(self):
        return GLACategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        return GLACategory(
            category_name=str(tile.get("category_name", "")),
            pensioner_category=as_bool(f.get("pensioner_category")),
            cover_type=str(f.get("cover_type", "Multiple") or "Multiple"),
            benefit_multiple=as_num(f.get("benefit_multiple"), as_int=False),
            cover_net_of_tax=as_bool(f.get("cover_net_of_tax")),
            include_orb=str(f.get("include_orb", "No") or "No"),
            nra=as_num(f.get("nra"), as_int=True),
            deferred_retirals=as_bool(f.get("deferred_retirals")),
            deferred_retirement_age=as_num(f.get("deferred_retirement_age"), as_int=True),
            include_conversion_option=as_bool(f.get("include_conversion_option")),
            conversion_option_structure=str(f.get("conversion_option_structure", "") or ""),
            include_waiver=as_bool(f.get("include_waiver")),
            include_cover_to_continue=as_bool(f.get("include_cover_to_continue")),
            ctc_definition=str(f.get("ctc_definition", "") or ""),
        )

    def validate_fields(self, c, i):
        out = []
        out += rules.check_choice_fields(self.code, FIELDS, c, i)
        out += rules.check_benefit_multiple(self.code, c, i, cover_type_attr="cover_type",
                                            maximum=CMD.benefit_multiple_max("GLA"))
        out += rules.check_nra(self.code, c, i)
        out += rules.check_deferred(self.code, c, i)
        return out


PRODUCT = GLA()
