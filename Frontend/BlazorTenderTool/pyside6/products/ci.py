"""Critical Illness. Fields verbatim from QFieldMap('CI').

Data-validation rules applied: product options (Cancer_Protect blocks the conversion
option), cover type gates the benefit multiple (0-3), the maximum-cover cap depends on the
product option, NRA 55-65 or Custom, deferred age shown-but-greyed until deferred retirals.
The Reinstatement Period list differs by variant (Standalone vs Accelerator), so it is two
variant-specific fields sharing one attribute.

2026-09-08 FIX (tender_tool_category_master.xlsx OpenItems #2): validate_fields() previously
called validation_lists.CI_MAX_COVER.get(product_option) [historical - now CMD.ci_max_cover()], which silently returns None for ANY unrecognised
product_option — and rules.check_amount(maximum=None) treats maximum=None as "no cap applies
to this field," not "the cap lookup failed." Those are different situations that were being
silently conflated: CI's cap always exists (it's a required, product_option-keyed lookup), so
an unrecognised product_option should raise a validation issue, not silently skip the cap
check entirely. Fixed below by checking cap is None separately and raising an explicit Issue
before falling through to the normal check_amount() path.

2026-09-08: also switched to products.rules.variant_from() (consolidated in products/rules.py
this same session) instead of a locally duplicated _variant_from() — see OpenItems #7. The old
local copy was byte-for-byte identical to lsdb.py's, confirmed via direct comparison.

2026-09-10 (CI rows 77-94 [Accelerator] / 224-240 [Standalone] pass): migrated every
dropdown/cap off hardcoded rules/validation_lists.py constants onto the parquet-backed
rules/category_master_data.py, same pattern as GLA/LSDB. Confirmed via direct xlwings
comparison of both live blocks that every field/option-list/cap is identical between
variants EXCEPT two already-known-shaped differences: Reinstatement Period (Standalone=4
options via Assumptions!B326:B329, Accelerator=6 via B326:B331 — already correctly modelled
pre-existing as two variant-restricted FieldSpecs) and ONE newly-confirmed, previously-
unmodeled bug: Cover to Continue is genuinely ACCELERATOR-ONLY in the live TT (row 94,
annotated "CTC not standard on New CI" in the Accelerator block; the Standalone block ends
cleanly at Reinstatement Period, row 240 — row 244 begins an unrelated Family Cover block,
confirmed via direct scan, not a missing/scrolled field). Previously `cover_to_continue` had
no `variants=` restriction at all, meaning Standalone CI incorrectly exposed a field that
does not exist for that variant in the live TT. Fixed by adding `variants={"accelerator"}`.
Also added the TT-confirmed blank-category defaults that were previously missing (same class
of false "needs attention" gap fixed in GLA/LSDB): NRA=65, Deferred Retirement Age=70
(Benefit Multiple's default of 2.0 was already correctly set pre-existing). A single-cell
anomaly (I234, one of twenty category columns in the Standalone NRA row, carrying a stray
'Y,N' validation instead of the NRA list) was found and confirmed to be an isolated artifact
— same class as GLA's Category-1 NRA 'Custom' outlier and LSDB's dead hidden row 62 — and is
NOT modelled.
"""
from dataclasses import dataclass
from typing import Optional, List
from products.base import Product, FieldSpec, Variant
from products import rules
from rules import category_master_data as CMD
from rules import field_defaults as FD
from core.coerce import as_bool, as_num
from core.models import Issue


@dataclass
class CICategory:
    category_name: str = ""
    variant: str = "standalone"          # "standalone" | "accelerator" (Main-Menu choice)
    product_option: str = "Core"
    cover_type: str = "Multiple"
    benefit_multiple: Optional[float] = None
    maximum_cover_amount: Optional[float] = None
    include_orb: str = "No"
    nra: Optional[int] = None
    deferred_retirals: bool = False
    deferred_retirement_age: Optional[int] = None
    include_conversion_option: bool = False
    reinstatement_of_gla_cover: bool = False
    reinstatement_period: str = ""
    cover_to_continue: bool = False


FIELDS: List[FieldSpec] = [
    FieldSpec("product_option", "Product option", "Benefit structure", "text", choices=CMD.options("CI_PRODUCT_OPTIONS")),
    FieldSpec("cover_type", "Cover type", "Benefit structure", "text", choices=CMD.options("COVER_TYPES_STD")),
    FieldSpec("benefit_multiple", "Benefit multiple", "Benefit structure", "num", numtype="float",
              enabled_when=rules.cover_type_uses_multiple, default=2.0),
    # 2026-09-30 (defaults audit): TT default (1,750,000, same for both variants) was
    # previously missing entirely.
    FieldSpec("maximum_cover_amount", "Maximum cover amount", "Cover amounts", "num", numtype="float",
              variants={"accelerator"}, default=FD.default("CI", "maximum_cover_amount", variant_key="accelerator")),
    FieldSpec("maximum_cover_amount", "Maximum cover amount", "Cover amounts", "num", numtype="float",
              variants={"standalone"}, default=FD.default("CI", "maximum_cover_amount", variant_key="standalone")),
    FieldSpec("include_orb", "Include ORB", "Benefit structure", "text", choices=CMD.options("INCLUDE_ORB")),
    FieldSpec("nra", "NRA", "NRA", "num", numtype="int", choices=CMD.nra_choices(), editable=True, default=65),
    FieldSpec("deferred_retirals", "Deferred retirals", "NRA", "bool"),
    FieldSpec("deferred_retirement_age", "Deferred retirement age", "NRA", "num", numtype="int",
              choices=CMD.options("DEFERRED_NRA_CHOICES"), enabled_when=lambda c: getattr(c, "deferred_retirals", False),
              default=70),
    FieldSpec("include_conversion_option", "Include conversion option", "Additional selections", "bool",
              enabled_when=lambda c: getattr(c, "product_option", None) not in rules.CI_NO_CONVERSION_OPTION),
    FieldSpec("reinstatement_of_gla_cover", "Reinstatement of GLA cover", "Additional selections", "bool"),
    # Reinstatement period: Standalone = SA list; Accelerator = SA list + 12/24 months.
    # 2026-09-30 (defaults audit): TT default ("30 days", confirmed present in both
    # variants' own choice lists) was previously missing entirely for both.
    FieldSpec("reinstatement_period", "Reinstatement period", "Additional selections", "text",
              choices=CMD.options("CI_REINSTATEMENT_SA"), variants={"standalone"},
              enabled_when=lambda c: getattr(c, "reinstatement_of_gla_cover", False),
              default=FD.default("CI", "reinstatement_period", variant_key="standalone")),
    FieldSpec("reinstatement_period", "Reinstatement period", "Additional selections", "text",
              choices=CMD.options("CI_REINSTATEMENT_ACC"), variants={"accelerator"},
              enabled_when=lambda c: getattr(c, "reinstatement_of_gla_cover", False),
              default=FD.default("CI", "reinstatement_period", variant_key="accelerator")),
    # 2026-09-10 FIX: Cover to Continue is Accelerator-only in the live TT (row 94, "CTC not
    # standard on New CI") — Standalone's block has no equivalent field at all (confirmed via
    # direct xlwings scan, not just an absent value). Previously shown for BOTH variants.
    FieldSpec("cover_to_continue", "Cover to continue", "Additional selections", "bool",
              variants={"accelerator"}),
]


class CI(Product):
    code = "CI"
    name = "Critical Illness"
    variants = [
        Variant("standalone", "Standalone"),
        Variant("accelerator", "Accelerator"),
    ]
    fields = FIELDS

    def new(self):
        return CICategory()

    def from_tile(self, tile):
        f = tile.get("fields", {}) or {}
        return CICategory(
            category_name=str(tile.get("category_name", "")),
            variant=rules.variant_from(tile),
            product_option=str(f.get("product_option", "Core") or "Core"),
            cover_type=str(f.get("cover_type", "Multiple") or "Multiple"),
            benefit_multiple=as_num(f.get("benefit_multiple"), as_int=False),
            maximum_cover_amount=as_num(f.get("maximum_cover_amount"), as_int=False),
            include_orb=str(f.get("include_orb", "No") or "No"),
            nra=as_num(f.get("nra"), as_int=True),
            deferred_retirals=as_bool(f.get("deferred_retirals")),
            deferred_retirement_age=as_num(f.get("deferred_retirement_age"), as_int=True),
            include_conversion_option=as_bool(f.get("include_conversion_option")),
            reinstatement_of_gla_cover=as_bool(f.get("reinstatement_of_gla_cover")),
            reinstatement_period=str(f.get("reinstatement_period", "") or ""),
            cover_to_continue=as_bool(f.get("cover_to_continue")),
        )

    def validate_fields(self, c, i):
        out = []
        out += rules.check_choice_fields(self.code, self.fields_for(c.variant), c, i)
        out += rules.check_benefit_multiple(self.code, c, i, cover_type_attr="cover_type",
                                            maximum=CMD.benefit_multiple_max("CI"))

        product_option = getattr(c, "product_option", None)
        cap = CMD.ci_max_cover(product_option)
        if cap is None:
            # 2026-09-08 FIX: an unrecognised product_option is a real data problem — the
            # cap lookup itself failed, not "no cap applies" — so raise explicitly instead
            # of silently falling through to check_amount(maximum=None), which would
            # perform no cap check at all (OpenItems #2).
            out.append(Issue(self.code, "product_option", i,
                             f"Unrecognised product option ({product_option!r}) — cannot "
                             f"determine the maximum cover cap. Must be one of: "
                             f"{', '.join(CMD.options('CI_PRODUCT_OPTIONS'))}."))
        else:
            out += rules.check_amount(self.code, c, i, "maximum_cover_amount", "Maximum cover amount",
                                      maximum=cap)

        out += rules.check_nra(self.code, c, i)
        out += rules.check_deferred(self.code, c, i)
        return out


PRODUCT = CI()
