"""Group Income Protection (GIP). Fields verbatim from QFieldMap('GIP').
The dropdown-style text fields (tax options, waiting period, etc.) were Excel
data-validation lists; their option lists can be added to `choices` later."""
from dataclasses import dataclass
from typing import Optional, List
from products.base import Product, FieldSpec
from products import rules
from rules import category_master_data as CMD
from rules import field_defaults as FD
from core.coerce import as_bool, as_num


@dataclass
class GIPCategory:
    category_name: str = ""
    cover_type: str = "Flat"
    nra: Optional[int] = None
    tax_options: str = ""
    escalation_type: str = ""
    escalation_pct: str = ""
    waiting_period: str = ""
    backdating: str = ""
    include_conversion_option: bool = False
    pre_ex_before: str = ""
    pre_ex_after: str = ""


# 2026-09-30 (defaults audit): every field below was missing a blank-category default
# entirely (only nra was later required via validate_fields(), but never actually
# pre-filled) despite the live TT's 'Category Inputs - Default' sheet (rows 272-287)
# populating all of them for a brand-new category. All 8 confirmed present in their own
# FieldSpec's CMD.options() choices list before being applied (see defaults-audit session
# notes) so none of these trip check_choice_fields() on a fresh category.
FIELDS: List[FieldSpec] = [
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text", choices=CMD.options("COVER_TYPES_GIPTIP")),
    FieldSpec("nra", "NRA", "NRA", "num", numtype="int", choices=CMD.nra_choices(giptip=True), editable=True,
              default=FD.default("GIP", "nra")),
    FieldSpec("tax_options", "Tax options", "Options", "text", choices=CMD.options("TAX_OPTIONS"),
              default=FD.default("GIP", "tax_options")),
    FieldSpec("escalation_type", "Escalation type", "Options", "text", choices=CMD.options("ESCALATION_TYPES_GIPTIP"),
              default=FD.default("GIP", "escalation_type")),
    FieldSpec("escalation_pct", "Escalation %", "Options", "text", choices=CMD.options("ESCALATION_PCTS"),
              default=FD.default("GIP", "escalation_pct")),
    FieldSpec("waiting_period", "Waiting period", "Options", "text", choices=CMD.options("WAITING_PERIODS_GIPTIP"),
              default=FD.default("GIP", "waiting_period")),
    FieldSpec("backdating", "Backdating", "Options", "text", choices=CMD.options("BACKDATING"),
              default=FD.default("GIP", "backdating")),
    FieldSpec("include_conversion_option", "Include conversion option", "Options", "bool"),
    FieldSpec("pre_ex_before", "Pre-existing (before)", "Options", "text", choices=CMD.options("PRE_EX"),
              default=FD.default("GIP", "pre_ex_before")),
    FieldSpec("pre_ex_after", "Pre-existing (after)", "Options", "text", choices=CMD.options("PRE_EX"),
              default=FD.default("GIP", "pre_ex_after")),
]


class GIP(Product):
    code = "GIP"
    name = "Group Income Protection"
    fields = FIELDS

    def new(self):
        return GIPCategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        def t(k):
            return str(f.get(k, "") or "")
        return GIPCategory(
            category_name=str(tile.get("category_name", "")),
            cover_type=str(f.get("cover_type", "Flat") or "Flat"),
            nra=as_num(f.get("nra"), as_int=True),
            tax_options=t("tax_options"),
            escalation_type=t("escalation_type"),
            escalation_pct=str(f.get("escalation_pct", "") or ""),
            waiting_period=t("waiting_period"),
            backdating=t("backdating"),
            include_conversion_option=as_bool(f.get("include_conversion_option")),
            pre_ex_before=t("pre_ex_before"),
            pre_ex_after=t("pre_ex_after"),
        )

    # 2026-09-30: TT-confirmed via direct xlwings trace of the 'GIP' pricing sheet's
    # row-4 formulas, cross-referenced against every Category Inputs row 272-287 (each
    # row number searched for literal absolute-reference occurrences anywhere in the
    # full row-4 formula text, not just the first 80 columns). Only these four Category
    # Inputs choice-fields are genuinely READ by the pricing engine (Tax Options -> AW4
    # tax-replicator branch, Escalation % -> AZ4 fixed-escalation/annuity chain, Waiting
    # Period -> BG4/BI4/BJ4 WP loading, Backdating -> BL4 backdating loading) - so these
    # are the ones now enforced as required. cover_type/include_conversion_option
    # already carry safe non-blank defaults ("Flat"/False) and don't need a check here.
    # escalation_type/pre_ex_before/pre_ex_after were confirmed NOT referenced anywhere
    # in the pricing row and are deliberately left optional/unvalidated.
    _PRICING_REQUIRED_KEYS = {"tax_options", "escalation_pct", "waiting_period", "backdating"}

    def validate_fields(self, c, i):
        # 2026-09-08: pass giptip=True — GIP uses its own NRA option list
        # (55, 60-65, "Custom NRA"), not the main products' 55-65/"Custom" list.
        # Required to avoid a regression once products/rules.py's check_nra()
        # switches from a hardcoded range to list-membership validation.
        out = rules.check_nra(self.code, c, i, giptip=True)
        pricing_fields = [f for f in self.fields if f.key in self._PRICING_REQUIRED_KEYS]
        out += rules.check_choice_fields(self.code, pricing_fields, c, i)
        return out


PRODUCT = GIP()
