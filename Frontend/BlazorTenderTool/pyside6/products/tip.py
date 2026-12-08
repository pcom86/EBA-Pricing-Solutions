"""Temporary Income Protection (TIP). Fields verbatim from QFieldMap('TIP')."""
from dataclasses import dataclass
from typing import Optional, List
from products.base import Product, FieldSpec
from products import rules
from rules import category_master_data as CMD
from rules import field_defaults as FD
from core.coerce import as_num
# 2026-09-28: removed the phantom 'initial_period_months' flat field (was free-text,
# no choices, never rendered in any UI - GIP/TIP use the rich DetailBenefitPage, not
# the flat grid). TT verification confirmed no such flat-grid field exists in the live
# Combined Tech Tool; the real 'Initial Period' (CatInput-Save col 168/210) already
# correctly maps to the rich model's initial.initial_period via ctr_export.py's
# _GIP_BD/_TIP_BD dicts. build_category_master.py had already flagged this exact
# overlap as unreconciled ("possible overlap with rich model's initial.initial_period").


@dataclass
class TIPCategory:
    category_name: str = ""
    cover_type: str = "Flat"
    nra: Optional[int] = None
    tax_options: str = ""
    escalation_type: str = ""
    escalation_pct: str = ""
    waiting_period: str = ""
    backdating: str = ""
    payment_period: str = ""
    pre_ex_before: str = ""
    pre_ex_after: str = ""


# 2026-09-30 (defaults audit): same gap as GIP - every field below was missing a
# blank-category default entirely despite the live TT's 'Category Inputs - Default'
# sheet (rows 291-305) populating all of them for a brand-new category. All 9 confirmed
# present in their own FieldSpec's CMD.options() choices list before being applied.
FIELDS: List[FieldSpec] = [
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text", choices=CMD.options("COVER_TYPES_GIPTIP")),
    FieldSpec("nra", "NRA", "NRA", "num", numtype="int", choices=CMD.nra_choices(giptip=True), editable=True,
              default=FD.default("TIP", "nra")),
    FieldSpec("tax_options", "Tax options", "Options", "text", choices=CMD.options("TAX_OPTIONS"),
              default=FD.default("TIP", "tax_options")),
    FieldSpec("escalation_type", "Escalation type", "Options", "text", choices=CMD.options("ESCALATION_TYPES_GIPTIP"),
              default=FD.default("TIP", "escalation_type")),
    FieldSpec("escalation_pct", "Escalation %", "Options", "text", choices=CMD.options("ESCALATION_PCTS"),
              default=FD.default("TIP", "escalation_pct")),
    FieldSpec("waiting_period", "Waiting period", "Options", "text", choices=CMD.options("WAITING_PERIODS_GIPTIP"),
              default=FD.default("TIP", "waiting_period")),
    FieldSpec("backdating", "Backdating", "Options", "text", choices=CMD.options("BACKDATING"),
              default=FD.default("TIP", "backdating")),
    FieldSpec("payment_period", "Payment period", "Options", "text", choices=CMD.options("PAYMENT_PERIODS_TIP"),
              default=FD.default("TIP", "payment_period")),
    FieldSpec("pre_ex_before", "Pre-existing (before)", "Options", "text", choices=CMD.options("PRE_EX"),
              default=FD.default("TIP", "pre_ex_before")),
    FieldSpec("pre_ex_after", "Pre-existing (after)", "Options", "text", choices=CMD.options("PRE_EX"),
              default=FD.default("TIP", "pre_ex_after")),
]


class TIP(Product):
    code = "TIP"
    name = "Temporary Income Protection"
    fields = FIELDS

    def new(self):
        return TIPCategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        def t(k):
            return str(f.get(k, "") or "")
        return TIPCategory(
            category_name=str(tile.get("category_name", "")),
            cover_type=t("cover_type") or "Flat",
            nra=as_num(f.get("nra"), as_int=True),
            tax_options=t("tax_options"),
            escalation_type=t("escalation_type"),
            escalation_pct=str(f.get("escalation_pct", "") or ""),
            waiting_period=t("waiting_period"),
            backdating=t("backdating"),
            payment_period=t("payment_period"),
            pre_ex_before=t("pre_ex_before"),
            pre_ex_after=t("pre_ex_after"),
        )

    # 2026-09-30: TT-confirmed via direct xlwings trace of the 'TIP' pricing sheet's
    # row-4 formulas, cross-referenced against every Category Inputs row 291-305. Only
    # these four Category Inputs choice-fields are genuinely READ by the pricing engine
    # (Tax Options -> AU4 tax-replicator branch, Escalation % -> AW4 fixed-escalation,
    # Waiting Period -> BE4/BF4 WP loading, Backdating -> BV4 backdated-payments lookup)
    # - so these are the ones now enforced as required. cover_type already carries a
    # safe non-blank default ("Flat"). escalation_type/payment_period/pre_ex_before/
    # pre_ex_after were confirmed NOT referenced anywhere in the pricing row (payment_
    # period in particular: zero matches in the full row-4 formula text) and are
    # deliberately left optional/unvalidated. TIP has no conversion-option field at all
    # (TT confirms 'Conversion Option Selected' is a hardcoded "No", not even a formula
    # reading Category Inputs — GIP-only, per products/gip.py).
    _PRICING_REQUIRED_KEYS = {"tax_options", "escalation_pct", "waiting_period", "backdating"}

    def validate_fields(self, c, i):
        # 2026-09-08: pass giptip=True — TIP uses its own NRA option list
        # (55, 60-65, "Custom NRA"), not the main products' 55-65/"Custom" list.
        # Required to avoid a regression once products/rules.py's check_nra()
        # switches from a hardcoded range to list-membership validation.
        out = rules.check_nra(self.code, c, i, giptip=True)
        pricing_fields = [f for f in self.fields if f.key in self._PRICING_REQUIRED_KEYS]
        out += rules.check_choice_fields(self.code, pricing_fields, c, i)
        return out


PRODUCT = TIP()
