"""
orb_details.py (root)

Rich per-category ORB (Optional Retirement/Risk Benefit) detail model.
INPUT-SIDE ONLY -- no pricing logic (pricing_engine ORB support is a
separate, not-yet-built workstream).

Confirmed against the live Combined Tech Tool (Combined Tech Tool_17_09.xlsb),
sheet 'ORB - Benefits', Cat 1 block (rows 7-72, cols D:M), audited 2026-10-02.

Scope confirmed: ORB genuinely applies to exactly 5 product columns --
GLA, LSDB-Standalone, CI-Standalone, LSDB-Accelerator, CI-Accelerator.
"Spouse GLA ORB"/"Spouse LSDB ORB" labels found in CatInput-Load/Save F26
are VESTIGIAL (no live Category Inputs row, no formula, no validation) --
do NOT model Spouse ORB.

The "Include ORB" selector (No/ORB/ORB Lite/Simple ORB/Simple ORB Lite)
already exists as `include_orb` on GLA/LSDB/CI (category_master_data.py,
INCLUDE_ORB option group). This module is the RICH DETAIL block that only
needs to be populated/editable once include_orb != "No" for that
product/category -- mirrors the existing enabled_when gating pattern used
for GIP/TIP (_apply_giptip_gating) and Extended Family Cover (_apply_extfc_gating).

Dropdown option groups and field metadata (kind: dropdown /
conditional_dropdown / numeric_free) are sourced from orb_master_data.py,
which reads orb_master_data.parquet -- never hardcoded in this module.
Use orb_master_data.options(field_key) for plain dropdown fields and
orb_master_data.conditional_options(field_key, rand_or_multiple_value) for
the 5 fields gated on rand_or_multiple (see FIELD_INFO kind values).
"""

from __future__ import annotations

from dataclasses import dataclass, field
from typing import Dict, List, Optional


# ---------------------------------------------------------------------------
# Product columns that genuinely carry ORB detail (live-confirmed; excludes
# the 4 unused "ORB Type Placeholder" columns and all non-ORB products).
# ---------------------------------------------------------------------------
ORB_PRODUCT_COLUMNS: List[str] = [
    "GLA",
    "LSDB_Standalone",
    "CI_Standalone",
    "LSDB_Accelerator",
    "CI_Accelerator",
]

# Maps an ORB product column back to the underlying product/variant whose
# include_orb field gates it (for enabled_when wiring in the UI layer).
# Value is (product_code, variant) -- variant is None for GLA (no variants).
ORB_COLUMN_SOURCE_PRODUCT: Dict[str, tuple] = {
    "GLA":              ("GLA",  None),
    "LSDB_Standalone":  ("LSDB", "standalone"),
    "CI_Standalone":    ("CI",   "standalone"),
    "LSDB_Accelerator": ("LSDB", "accelerator"),
    "CI_Accelerator":   ("CI",   "accelerator"),
}

# Number of Age Band rows in the live sheet (rows 30-49 => 20 slots; not
# every product populates all 20 -- e.g. live Cat 1 GLA column used 19,
# LSDB-SA used 16, Accelerator columns used 6). The app should allow up to
# this many rows but not require all of them populated.
MAX_AGE_BANDS: int = 20


@dataclass
class OrbAgeBand:
    """One row of the 'Age Bands <=' table (rows 30-49 in the live sheet).
    CONFIRMED FREE-TYPED NUMERIC -- no data validation found on these cells
    in a full-block re-scan (2026-10-02). No min/max cap found either."""
    start_age: Optional[float] = None


@dataclass
class OrbFlexCategory:
    """One row of the FLEX Categories table (rows 63-66): A/B/C/D multiples.
    CONFIRMED FREE-TYPED NUMERIC -- no validation, no cap found."""
    label: str = ""          # "A" / "B" / "C" / "D"
    multiple: Optional[float] = None


def _default_flex_categories() -> List["OrbFlexCategory"]:
    return [
        OrbFlexCategory(label="A"),
        OrbFlexCategory(label="B"),
        OrbFlexCategory(label="C"),
        OrbFlexCategory(label="D"),
    ]


@dataclass
class OrbProductDetail:
    """Full rich ORB detail block for ONE product column within ONE
    category. Dropdown fields reference option groups loaded by
    orb_master_data.py (parquet-backed) -- never hardcoded here.

    Field groups, with live-sheet row references for traceability:
    """

    # --- ORB structure (rows 9-15) ---
    benefit_structure: Optional[str] = None               # dropdown: benefit_structure
    rand_or_multiple: Optional[str] = None                 # dropdown: rand_or_multiple
    max_total_flex_cover: Optional[float] = None           # dropdown: conditional on rand_or_multiple (OPEN ITEM, see orb_master_data.py)
    max_on_joining: Optional[float] = None                 # dropdown: conditional on rand_or_multiple
    max_at_anniversary: Optional[float] = None             # dropdown: conditional on rand_or_multiple
    max_life_event: Optional[float] = None                 # dropdown: conditional on rand_or_multiple

    # --- Age Banded Rates setup (rows 19-27) ---
    age_definition: Optional[str] = None                   # dropdown: age_definition
    specified_date_day: Optional[int] = None               # dropdown: specified_date_day
    specified_date_month: Optional[str] = None             # dropdown: specified_date_month
    increments_offered: Optional[float] = None             # dropdown: conditional on rand_or_multiple
    core_cover_applicable_1: Optional[str] = None          # dropdown: core_cover_applicable_1 (row 26)
    separate_core_orb_combination_1: Optional[str] = None  # dropdown: separate_core_orb_combination_1 (row 27)

    # --- Age Bands <= (rows 30-49, up to MAX_AGE_BANDS bands) ---
    age_bands: List[OrbAgeBand] = field(default_factory=list)

    # --- Flexible Risk Benefits Inputs (rows 53-59) ---
    flexible_increments_allowed: Optional[str] = None            # dropdown: flexible_increments_allowed (row 53)
    max_level_change: Optional[float] = None                     # FREE-TYPED, no validation/cap found (row 54)
    total_insured_eoh_display_based_on: Optional[str] = None     # dropdown: total_insured_eoh_display_based_on (row 55)
    max_voluntary_flex: Optional[float] = None                   # FREE-TYPED, no validation/cap found (row 56)
    core_cover_applicable_2: Optional[str] = None                # dropdown: core_cover_applicable_2 (row 58, distinct cell from _1)
    separate_core_orb_combination_2: Optional[str] = None        # dropdown: separate_core_orb_combination_2 (row 59)

    # --- FLEX Categories (rows 63-66) ---
    flex_categories: List[OrbFlexCategory] = field(default_factory=_default_flex_categories)


@dataclass
class OrbCategoryBenefit:
    """ORB rich detail for one Category (1-20), holding one OrbProductDetail
    per ORB-eligible product column that is actually active for that
    category (gated by that product/variant's include_orb != 'No')."""

    category_code: int
    products: Dict[str, OrbProductDetail] = field(default_factory=dict)

    def detail_for(self, column: str) -> OrbProductDetail:
        """Get-or-create the detail block for a product column."""
        if column not in ORB_PRODUCT_COLUMNS:
            raise ValueError(f"Unknown ORB product column: {column!r}")
        return self.products.setdefault(column, OrbProductDetail())

    def is_active(self, column: str, scheme_state) -> bool:
        """True if this category's underlying product/variant has
        include_orb != 'No' -- i.e. whether this column's detail block
        should be shown/editable at all. `scheme_state` lookup wiring
        (resolving the live include_orb value for this category+product)
        is left to the UI/page layer, consistent with how
        enabled_when lambdas are wired elsewhere in the app (e.g.
        products/fc.py's FAMILY_UNITS_WITH_SPOUSE pattern) -- this method
        is a placeholder documenting the intended call site, not a
        working implementation, since it needs access to the live
        category object which this module intentionally does not import
        (avoids a circular dependency on products/*.py).
        """
        raise NotImplementedError(
            "Wire this at the UI/page layer via enabled_when, same "
            "pattern as _apply_giptip_gating / _apply_extfc_gating -- "
            "do not implement scheme-state lookups inside this module."
        )


# ---------------------------------------------------------------------------
# Scheme-level ORB control fields (live on 'Inputs' sheet, confirmed
# 2026-10-02). NOT per-category -- one value per scheme/quote. Both are
# free Yes/No text in the live TT (no data validation found), so modeled
# here as plain booleans rather than dropdown-constrained strings.
# ---------------------------------------------------------------------------
@dataclass
class OrbSchemeSettings:
    use_single_table_orb: bool = False    # Inputs!D92  "Use_Single_table_ORB"
    use_single_table_sorb: bool = False   # Inputs!D104 "Use_Single_table_SORB"
