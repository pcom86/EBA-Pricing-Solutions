"""Education — ONE backend product with two frontends (variants):

    • Educate a Child    (basis "Multiple")
    • Education Guardian  (basis "Guardian")

Data-validation rules applied:
  Educate a Child — Cover type: Multiple / Cover in member data; Benefit Multiple limited to
                    0.5/1/1.5/2 (choices-list, not a numeric cap) and only enabled when cover
                    type is Multiple; Maximum Cover capped at 20,000,000; NRA 55-65 or Custom;
                    deferred age greyed until deferred retirals.
  Education Guardian — Cover type fixed to "Guardian"; Benefit Multiple and Maximum Cover do
                    NOT appear (they are restricted to the Educate-a-Child variant); NRA and
                    deferred age as above.
The variant only changes the label, the cover-type list, which fields appear, and the
downstream `basis` — no duplicated block.
"""
from dataclasses import dataclass
from typing import Optional, List

from products.base import Product, FieldSpec, Variant
from products import rules
import rules.category_master_data as CMD
from rules import field_defaults as FD
from core.coerce import as_bool, as_num

EAC = "eac"
GUARDIAN = "guardian"


@dataclass
class EducationCategory:
    category_name: str = ""
    variant: str = EAC                       # which frontend this category is entered under
    cover_type: str = "Multiple"
    benefit_multiple: Optional[float] = None
    maximum_cover: Optional[float] = None
    nra: Optional[int] = None
    deferred_retirals: bool = False
    deferred_retirement_age: Optional[int] = None
    include_cover_to_continue: bool = False

    @property
    def basis(self) -> str:
        """The downstream benefit basis (the workbook's D189:W189 value)."""
        return "Guardian" if self.variant == GUARDIAN else "Multiple"


# 2026-09-30 (defaults audit): benefit_multiple/maximum_cover (EAC-only) and nra/
# deferred_retirement_age (shared across both variants) were all missing a blank-category
# default despite the live TT's 'Category Inputs - Default' sheet (rows 185-197) populating
# every one of them. nra/deferred_retirement_age have no `variants=` restriction (ONE
# FieldSpec covers both EAC and Guardian), and both variants were directly confirmed to
# share the identical TT value (nra=65, deferred_retirement_age=70) - no separate Guardian
# default block exists anywhere in the sheet (confirmed via full-sheet text search) - so a
# single lookup keyed to either variant is correct; "eac" used here as it's this product's
# default_variant().
FIELDS: List[FieldSpec] = [
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text",
              choices=CMD.options("COVER_TYPES_EAC"), variants={EAC}, default="Multiple"),
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text",
              choices=CMD.options("COVER_TYPES_GUARDIAN"), variants={GUARDIAN}, default="Guardian"),
    FieldSpec("benefit_multiple", "Benefit multiple", "Benefit structure", "num", numtype="float",
              choices=CMD.options("EDU_BENEFIT_MULTIPLES"), variants={EAC}, enabled_when=rules.cover_type_uses_multiple,
              default=FD.default("Education", "benefit_multiple", variant_key="eac")),
    FieldSpec("maximum_cover", "Maximum cover", "Cover amounts", "num", numtype="float", variants={EAC},
              default=FD.default("Education", "maximum_cover", variant_key="eac")),
    FieldSpec("nra", "NRA", "NRA", "num", numtype="int", choices=CMD.nra_choices(), editable=True,
              default=FD.default("Education", "nra", variant_key="eac")),
    FieldSpec("deferred_retirals", "Deferred retirals", "NRA", "bool"),
    FieldSpec("deferred_retirement_age", "Deferred retirement age", "NRA", "num", numtype="int",
              choices=CMD.options("DEFERRED_NRA_CHOICES"), enabled_when=lambda c: getattr(c, "deferred_retirals", False),
              default=FD.default("Education", "deferred_retirement_age", variant_key="eac")),
    FieldSpec("include_cover_to_continue", "Include cover to continue", "Additional selections", "bool"),
]


class Education(Product):
    code = "Education"
    name = "Education"
    variants = [
        Variant(EAC, "Educate a Child", basis="Multiple"),
        Variant(GUARDIAN, "Education Guardian", basis="Guardian"),
    ]
    fields = FIELDS

    def new(self):
        return EducationCategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        variant = rules.variant_from(tile, default=EAC)
        cover = str(f.get("cover_type") or ("Guardian" if variant == GUARDIAN else "Multiple"))
        return EducationCategory(
            category_name=str(tile.get("category_name", "")),
            variant=variant,
            cover_type=cover,
            benefit_multiple=as_num(f.get("benefit_multiple"), as_int=False),
            maximum_cover=as_num(f.get("maximum_cover"), as_int=False),
            nra=as_num(f.get("nra"), as_int=True),
            deferred_retirals=as_bool(f.get("deferred_retirals")),
            deferred_retirement_age=as_num(f.get("deferred_retirement_age"), as_int=True),
            include_cover_to_continue=as_bool(f.get("include_cover_to_continue")),
        )

    def validate_fields(self, c, i):
        out = []
        if getattr(c, "variant", EAC) != GUARDIAN:
            out += rules.check_num_choice(
                self.code, c, i, "benefit_multiple", "Benefit multiple",
                choices=CMD.options("EDU_BENEFIT_MULTIPLES"),
                cover_type_attr="cover_type",
            )
            cap, soft = CMD.max_cover_cap("Education")
            out += rules.check_amount(self.code, c, i, "maximum_cover", "Maximum cover", maximum=cap, soft=soft)
        out += rules.check_nra(self.code, c, i)
        out += rules.check_deferred(self.code, c, i)
        return out


PRODUCT = Education()
