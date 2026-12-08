"""Rich per-category benefit definitions for the products whose benefit sheets don't fit the
flat category grid — GIP, TIP and Extended Family Cover. These mirror the Combined Tech Tool's
'GIP - Benefits', 'TIP - Benefits' and 'Extended Family - Benefits' sheets exactly:

  GIP / TIP  — per category, an Initial Period and an Extended Period side by side, each with
               a disability type, an initial-period length, a waiver toggle, four "% of the
               first/next <threshold> of monthly salary" layers, a 'plus an additional' layer
               and an overall maximum; then Waivers (waiver % specified, employer, employee)
               and an HCC Waiver block.
  Extended FC — per category, the two 'Ext Other Fam / Ext Parents' toggles, proportion males,
               average annual salary, the two 'dist available' toggles, and two age-band
               tables (parents, and extended family) of [start age, end age, cover amount].

Pure data (no Qt). Defaults match the sheets so a freshly-coded category looks like the tool's
starting point. The master-detail editor (ui/benefit_editor.py) reads and writes these; they
live per quote on Quote.benefit_details[product_code][category_code]."""
from dataclasses import dataclass, field
from typing import Optional, List
from rules import category_master_data as CMD

# -- dropdown option lists (from the benefit sheets' data-validation cells) --
# 2026-09-09 (OpenItems #5): the four lists below were CONFIRMED WRONG via direct xlwings
# inspection of the live Combined Tech Tool ('GIP - Benefits' / 'TIP - Benefits' sheets,
# checked across both existing category blocks to rule out a one-off/stale workbook
# artifact) and have been corrected to match the TT's real Data Validation lists exactly —
# the same class of issue as the old NRA_MIN/MAX range (OpenItems #1), just here. The old
# (wrong) values are recorded in each comment for traceability.
DISABILITY_TYPES = CMD.options("DISABILITY_TYPES")
# TT-confirmed (Assumptions!C536:C537): GIP's EXTENDED Period disability type is validated
# against a narrower list than the Initial Period's — NOT the same DISABILITY_TYPES above.
# TT-confirmed: this list is NOT enforced for TIP's Extended Period at all (no DV cell found
# on either category block checked) — treated as a genuine GIP/TIP product difference, not
# applied to TIP.
EXTENDED_DISABILITY_TYPES = CMD.options("EXTENDED_DISABILITY_TYPES")
# was: ["6 months", "12 months", "24 months", "36 months", "To NRA"] — wrong values/count.
# TT-confirmed (Assumptions!C519:C525), same list for both GIP and TIP's Initial Period.
INITIAL_PERIODS = CMD.options("INITIAL_PERIODS")
YES_NO = CMD.options("YES_NO")
# was: ["N/A", "Yes", "No"] — wrong values entirely.
# TT-confirmed ('Input Lists'!BH6:BH8), same list for both GIP and TIP.
WAIVER_PCT_SPECIFIED = CMD.options("WAIVER_PCT_SPECIFIED")
# was: ["Nominal Amount", "% of Salary", "% of Benefit"] — wrong values entirely.
# TT-confirmed ('Input Lists'!AP8:AP9). This is the HCC Waiver's payment type; TT-confirmed
# this dropdown exists for GIP only — TIP has no validation on this field at all.
PAYMENT_TYPES = CMD.options("PAYMENT_TYPES")
# was: ["Same as Core", "Fixed %", "CPI", "None"] — wrong values entirely. This is the HCC
# Waiver's escalation type (distinct from rules/validation_lists.py's ESCALATION_TYPES_GIPTIP,
# which is the separate flat-category-field list — no collision, just a shared short name).
# TT-confirmed ('Input Lists'!AR8:AR10). GIP-only, same basis as PAYMENT_TYPES above.
ESCALATION_TYPES = CMD.options("ESCALATION_TYPES_HCC")
# TT-confirmed (Assumptions!B902:B903). GIP-only, same basis as PAYMENT_TYPES above.
HCC_PAYMENT_PERIODS = [int(value) for value in CMD.options("HCC_PAYMENT_PERIODS")]


@dataclass
class BenefitLayer:
    """One "<pct> of the first/next <threshold> of monthly salary" row."""
    pct: Optional[float] = None
    threshold: Optional[float] = None


def _default_layers() -> List[BenefitLayer]:
    # first layer 75% of the first 99,999,999; the next three empty (as per the sheet)
    return [BenefitLayer(0.75, 99999999.0), BenefitLayer(0.0, 0.0),
            BenefitLayer(0.0, 0.0), BenefitLayer(0.0, 0.0)]


@dataclass
class PeriodDef:
    """One of the two parallel definitions (Initial Period / Extended Period)."""
    disability_type: str = "Own Occ, Any Empl"
    initial_period: str = "24 months"
    waiver_included: str = "No"
    layers: List[BenefitLayer] = field(default_factory=_default_layers)
    plus_additional_pct: Optional[float] = 0.0
    plus_additional_threshold: Optional[float] = 0.0
    overall_maximum: Optional[float] = 300000.0


@dataclass
class HCCWaiver:
    include: str = "No"
    payment_period_months: Optional[int] = 12
    payment_type: str = "Nominal Amount"
    nominal_amount: Optional[float] = 0.0
    escalation_type: str = "Same as Core"
    escalation_pct: Optional[float] = 0.0


def _default_extended_period() -> PeriodDef:
    """2026-09-09: Extended Period's own default, distinct from Initial's. TT-confirmed
    (both 'Default Benefits - GIP' and 'Default Benefits - TIP' blank-template sheets):
    disability_type defaults to "Alt Occ, Any Empl" for Extended — NOT "Own Occ, Any Empl"
    (Initial's default), which is not even a valid Extended value per EXTENDED_DISABILITY_
    TYPES. All other PeriodDef fields are unchanged/shared with Initial's default."""
    return PeriodDef(disability_type="Alt Occ, Any Empl")


@dataclass
class GIPTIPBenefit:
    """One category's GIP or TIP benefit definition (both sheets share this structure)."""
    category_name: str = ""
    initial: PeriodDef = field(default_factory=PeriodDef)
    extended: PeriodDef = field(default_factory=_default_extended_period)
    waiver_pct_specified: str = "N/A"
    employer_waiver: Optional[float] = 0.0
    employee_waiver: Optional[float] = 0.0
    hcc: HCCWaiver = field(default_factory=HCCWaiver)


@dataclass
class AgeBand:
    start_age: Optional[int] = None
    end_age: Optional[int] = None
    cover: Optional[float] = None


def _default_parent_bands() -> List[AgeBand]:
    return [AgeBand(30, 64, 10000.0), AgeBand(65, 74, 10000.0), AgeBand(75, 100, 10000.0)]


def _default_family_bands() -> List[AgeBand]:
    return [AgeBand(0, 5, 2500.0), AgeBand(6, 13, 10000.0), AgeBand(14, 21, 10000.0),
            AgeBand(22, 45, 10000.0), AgeBand(46, 64, 20000.0), AgeBand(65, 74, 20000.0),
            AgeBand(75, 100, 20000.0)]


@dataclass
class ExtFCBenefit:
    """One category's Extended Family Cover definition (parents + extended family bands)."""
    category_name: str = ""
    ext_other_fam_selected: str = "No"
    # 2026-09-30 (defaults audit): TT-confirmed via direct xlwings read of
    # 'Default Benefits - Ext FC'!row 2 (Ext Parents Selected) across all 4 visible
    # category columns - the live default is "Yes", not "No". This was the one genuine
    # mismatch found for Extended Family Cover in the full defaults audit (its other two
    # rich-model defaults, proportion_males/average_annual_salary, are confirmed
    # read-only/computed-at-export fields per the 2026-09-29 session and were
    # deliberately left untouched here).
    ext_parents_selected: str = "Yes"
    proportion_males: Optional[float] = None
    average_annual_salary: Optional[float] = None
    extended_parent_dist_available: str = "No"
    extended_family_dist_available: str = "No"
    parent_bands: List[AgeBand] = field(default_factory=_default_parent_bands)
    family_bands: List[AgeBand] = field(default_factory=_default_family_bands)


# Which products use the rich editor, and which model each uses.
from orb_details import OrbProductDetail  # ORB PATCH 2026-10-02

DETAIL_PRODUCTS = {
    "GIP": GIPTIPBenefit,
    "TIP": GIPTIPBenefit,
    "Extended Family Cover": ExtFCBenefit,
    "GLA": OrbProductDetail,      # ORB PATCH 2026-10-02 (re-applied)
    "LSDB": OrbProductDetail,     # ORB PATCH 2026-10-02 (re-applied)
    "CI": OrbProductDetail,       # ORB PATCH 2026-10-02 (re-applied)
}


def new_detail(product_code: str):
    """A fresh, fully-defaulted benefit-detail object for a product that uses the editor."""
    cls = DETAIL_PRODUCTS.get(product_code)
    return cls() if cls else None
