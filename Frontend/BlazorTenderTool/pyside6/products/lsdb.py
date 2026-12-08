"""LSDB. Fields transcribed verbatim from the workbook's QFieldMap('LSDB').

2026-09-08: switched to products.rules.variant_from() (consolidated in products/rules.py
this same session) instead of a locally duplicated _variant_from() — see OpenItems #7. The
old local copy was byte-for-byte identical to ci.py's, confirmed via direct comparison. No
other change in this file.

2026-09-10 (LSDB rows 53-74 [Accelerator] / 200-221 [Standalone] pass): migrated every
dropdown/cap off hardcoded rules/validation_lists.py constants onto the parquet-backed
rules/category_master_data.py, same pattern as GLA. Confirmed via direct xlwings comparison
of BOTH variant blocks that they share an identical field list and identical option lists/
caps for every field with exactly ONE genuine exception: Benefit Multiple's TT-confirmed
BLANK-CATEGORY DEFAULT differs by variant (Accelerator=3, Standalone=2) even though both
share the same cap (LSDB_Max_Multiple=5.0, confirmed via CMD.benefit_multiple_max). This is
modelled as two FieldSpec entries (one per variant, via the existing `variants=`
restriction) rather than extending FieldSpec with a new per-variant-default mechanism,
since `variants=` already exists and Product.fields_for() already filters to exactly one of
the two specs for any given variant. Also added the other TT-confirmed blank-category
defaults that were previously missing (causing false "needs attention" reds on a fresh,
untouched category — same class of gap fixed in GLA): NRA=65, Deferred Retirement Age=70,
Waiting Period=6, Reduction Period="Income Tapering", LSDB Installment Period=40. A stray,
hidden, zero-height, unlabeled row (row 62, between the NRA section header and the NRA
field itself in the Accelerator block) was found and confirmed to be dead workbook cruft —
no rendered label, no real consumer — and is NOT modelled here.

NOTE: cover_type_uses_multiple is kept sourced from rules/validation_lists.py (VL) rather
than category_master_data.py (CMD) — it's a pure predicate FUNCTION, not a data list/cap,
so there is nothing to migrate off a hardcoded constant; confirmed CMD has no equivalent.
"""
from dataclasses import dataclass
from typing import Optional, List
from products.base import Product, FieldSpec, Variant
from products import rules
from rules import category_master_data as CMD
from rules import field_defaults as FD
from core.coerce import as_bool, as_num


@dataclass
class LSDBCategory:
    category_name: str = ""
    variant: str = "standalone"          # "standalone" | "accelerator" (Main-Menu choice)
    cover_type: str = "Multiple"
    benefit_multiple: Optional[float] = None
    maximum_cover_amount: Optional[float] = None
    cover_net_of_tax: bool = False
    include_orb: str = "No"
    nra: Optional[int] = None
    deferred_retirals: bool = False
    deferred_retirement_age: Optional[int] = None
    include_conversion_option: bool = False
    definition_of_disability: str = "Own or Similar"
    waiting_period: Optional[int] = None
    reduction_period: str = ""
    include_installments: bool = False
    lsdb_installment_period: str = ""
    allow_backdating: bool = False


FIELDS: List[FieldSpec] = [
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text", choices=CMD.options("COVER_TYPES_STD")),
    # Benefit Multiple: same field, same cap, but a different TT-confirmed blank-category
    # default per variant (Accelerator=3, Standalone=2) - see module docstring. Only one of
    # these two specs is ever active for a given variant (Product.fields_for() filters on
    # `variants=`), so the grid/validation code never sees both at once.
    FieldSpec("benefit_multiple", "Benefit multiple", "Benefit structure", "num", numtype="float",
              enabled_when=rules.cover_type_uses_multiple, variants={"accelerator"}, default=3.0),
    FieldSpec("benefit_multiple", "Benefit multiple", "Benefit structure", "num", numtype="float",
              enabled_when=rules.cover_type_uses_multiple, variants={"standalone"}, default=2.0),
    # 2026-09-30 (defaults audit): TT default (8,500,000, same for both variants) was
    # previously missing entirely - added here via rules/field_defaults.py. Both variants
    # confirmed to share this same value (unlike Benefit Multiple above, which genuinely
    # differs by variant), so a single variant-agnostic lookup with variant_key=None would
    # also work, but the parquet stores it per-variant for consistency/traceability with
    # how it was directly observed in each of the TT's two default blocks.
    FieldSpec("maximum_cover_amount", "Maximum cover amount", "Cover amounts", "num", numtype="float",
              variants={"accelerator"}, default=FD.default("LSDB", "maximum_cover_amount", variant_key="accelerator")),
    FieldSpec("maximum_cover_amount", "Maximum cover amount", "Cover amounts", "num", numtype="float",
              variants={"standalone"}, default=FD.default("LSDB", "maximum_cover_amount", variant_key="standalone")),
    FieldSpec("cover_net_of_tax", "Cover net of tax", "Benefit structure", "bool"),
    FieldSpec("include_orb", "Include ORB", "Benefit structure", "text", choices=CMD.options("INCLUDE_ORB")),
    FieldSpec("nra", "NRA", "NRA", "num", numtype="int", choices=CMD.nra_choices(), editable=True, default=65),
    FieldSpec("deferred_retirals", "Deferred retirals", "NRA", "bool"),
    # 2026-10-01 (defaults audit continuation): Deferred Retirement Age's TT-confirmed
    # blank-category default genuinely DIFFERS by variant (Accelerator=75, Standalone=70) -
    # confirmed via direct formula-level read of 'Category Inputs - Default'!D65 (literal
    # "75") vs !D212 (literal "70"), same class of per-variant difference already modelled
    # for Benefit Multiple above. Previously a single non-variant-split FieldSpec defaulted
    # both variants to 70, silently giving Accelerator LSDB categories the wrong blank-
    # category default. Split into two variant-restricted specs, same pattern as
    # Benefit Multiple, sourced from rules/field_defaults.py for traceability.
    FieldSpec("deferred_retirement_age", "Deferred retirement age", "NRA", "num", numtype="int",
              choices=CMD.options("DEFERRED_NRA_CHOICES"), enabled_when=lambda c: getattr(c, "deferred_retirals", False),
              variants={"accelerator"}, default=FD.default("LSDB", "deferred_retirement_age", variant_key="accelerator")),
    FieldSpec("deferred_retirement_age", "Deferred retirement age", "NRA", "num", numtype="int",
              choices=CMD.options("DEFERRED_NRA_CHOICES"), enabled_when=lambda c: getattr(c, "deferred_retirals", False),
              variants={"standalone"}, default=FD.default("LSDB", "deferred_retirement_age", variant_key="standalone")),
    FieldSpec("include_conversion_option", "Include conversion option", "Additional selections", "bool"),
    FieldSpec("definition_of_disability", "Definition of disability", "Additional selections", "text",
              choices=CMD.options("DISABILITY_DEFS")),
    FieldSpec("waiting_period", "Waiting period (months)", "Additional selections", "num", numtype="int",
              choices=CMD.options("WAITING_PERIODS_LSDB"), default=6),
    FieldSpec("reduction_period", "Reduction period", "Additional selections", "text",
              choices=CMD.options("REDUCTION_PERIODS"), default="Income Tapering"),
    FieldSpec("include_installments", "Include installments", "Additional selections", "bool"),
    FieldSpec("lsdb_installment_period", "Installment period", "Additional selections", "text",
              choices=CMD.options("LSDB_INSTALLMENT_PERIODS"), enabled_when=lambda c: getattr(c, "include_installments", False),
              default=40),
    FieldSpec("allow_backdating", "Allow backdating", "Additional selections", "bool"),
]


class LSDB(Product):
    code = "LSDB"
    name = "LSDB"
    # One product, two frontends. Per the workbook these shared the same field list and
    # outputs; only the block's placement differed (LSDB_SA_Input_Range vs
    # LSDB_Acc_Input_Range). Collapsed here to a single block + a variant selector.
    # 2026-09-10: confirmed via direct xlwings comparison of both live blocks - field list,
    # option lists and caps are identical; the ONE real difference (Benefit Multiple's
    # default) is modelled via two variant-restricted FieldSpecs above, not here.
    variants = [
        Variant("standalone", "Standalone"),
        Variant("accelerator", "Accelerator"),
    ]
    fields = FIELDS

    def new(self):
        return LSDBCategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        return LSDBCategory(
            category_name=str(tile.get("category_name", "")),
            variant=rules.variant_from(tile),
            cover_type=str(f.get("cover_type", "Multiple") or "Multiple"),
            benefit_multiple=as_num(f.get("benefit_multiple"), as_int=False),
            maximum_cover_amount=as_num(f.get("maximum_cover_amount"), as_int=False),
            cover_net_of_tax=as_bool(f.get("cover_net_of_tax")),
            include_orb=str(f.get("include_orb", "No") or "No"),
            nra=as_num(f.get("nra"), as_int=True),
            deferred_retirals=as_bool(f.get("deferred_retirals")),
            deferred_retirement_age=as_num(f.get("deferred_retirement_age"), as_int=True),
            include_conversion_option=as_bool(f.get("include_conversion_option")),
            definition_of_disability=str(f.get("definition_of_disability", "Own or Similar") or "Own or Similar"),
            waiting_period=as_num(f.get("waiting_period"), as_int=True),
            reduction_period=str(f.get("reduction_period", "") or ""),
            include_installments=as_bool(f.get("include_installments")),
            lsdb_installment_period=str(f.get("lsdb_installment_period", "") or ""),
            allow_backdating=as_bool(f.get("allow_backdating")),
        )

    def validate_fields(self, c, i):
        out = []
        out += rules.check_choice_fields(self.code, self.fields_for(c.variant), c, i)
        out += rules.check_benefit_multiple(self.code, c, i, cover_type_attr="cover_type",
                                            maximum=CMD.benefit_multiple_max("LSDB"))
        cap, soft = CMD.max_cover_cap("LSDB")
        out += rules.check_amount(self.code, c, i, "maximum_cover_amount", "Maximum cover amount",
                                  maximum=cap, soft=soft)
        out += rules.check_nra(self.code, c, i)
        out += rules.check_deferred(self.code, c, i)
        return out


PRODUCT = LSDB()
