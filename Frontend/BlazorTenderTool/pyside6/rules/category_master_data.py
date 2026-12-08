"""
rules/category_master_data.py
------------------------------
Loader for the Category Inputs master-validation data (the tender_tool_category_master.xlsx
-> category_to_parquet.py -> *.parquet pipeline). Mirrors rules/scheme_master_data.py's
contract exactly: fails loudly at import time if the parquet files are missing, and exposes
small, cheap lookup functions that products/*.py and ui/benefit_model.py / detail_page.py
call instead of hardcoding option lists or caps.

Drop this file at rules/category_master_data.py alongside the existing
rules/scheme_master_data.py. Category Parquet files are stored under
shared/master-data/category/.

USAGE (from a product file, e.g. products/gla.py):
    from rules import category_master_data as CMD

    FIELDS = CMD.fields_for("GLA")                      # -> list[FieldSpec]-ready dict rows
    orb_options = CMD.options("INCLUDE_ORB")             # -> ["No", "ORB", ...]
    nra_lo, nra_hi = CMD.nra_bounds()                    # -> resolves the OpenItems #1 conflict
                                                          #    from ONE place once fixed in the sheet
    cap = CMD.ci_max_cover(product_option)                # -> float or None (explicitly, not silent)
    mult_max = CMD.benefit_multiple_max("GLA")            # -> 10.0
    cover_cap, soft = CMD.max_cover_cap("LSDB")            # -> (8500000.0, True)
"""
from __future__ import annotations

from pathlib import Path
from functools import lru_cache
from typing import Optional, Tuple, List, Dict, Any

import pandas as pd
from rules.shared_data_paths import CATEGORY_MASTER_DATA_DIR

_DATA_DIR = CATEGORY_MASTER_DATA_DIR

_REQUIRED = [
    "category_fields.parquet",
    "category_detail_fields.parquet",
    "category_dropdowns.parquet",
    "category_keyed_caps.parquet",
    "category_cross_field_rules.parquet",
]

# Compatibility bootstrap, not a choice source: these values have fixed semantics in
# the existing member and benefit rules. Unsupported edits require a versioned migration.
_CHOICE_COMPATIBILITY = {
    "DISABILITY_TYPES": frozenset(("Own Occ, Any Empl", "Own Occ, Own Empl",
                                   "Alt Occ, Any Empl", "Alt Occ, Own Empl",
                                   "Any Occ, Any Empl")),
    "EXTENDED_DISABILITY_TYPES": frozenset(("Alt Occ, Any Empl", "Any Occ, Any Empl")),
    "INITIAL_PERIODS": frozenset(("6 months", "9 months", "12 months", "15 months",
                                    "18 months", "21 months", "24 months")),
    "YES_NO": frozenset(("No", "Yes")),
    "WAIVER_PCT_SPECIFIED": frozenset(("N/A", "Same For All", "As Per Data")),
    "HCC_PAYMENT_PERIODS": frozenset(("12", "24")),
    "PAYMENT_TYPES": frozenset(("As Per Member Data", "Nominal Amount")),
    "ESCALATION_TYPES_HCC": frozenset(("Same as Core", "Indemnify", "Other")),
    "MEMBER_GENDER": frozenset(("M", "F")),
    "MEMBER_STATUS": frozenset(("A", "DB", "P", "IH", "S")),
    "MEMBER_JUDGEMENT": frozenset(("Allow", "Investigate")),
}


def choice_compatibility_groups() -> Tuple[str, ...]:
    return tuple(_CHOICE_COMPATIBILITY)


def validate_choice_group(group: str, values: Tuple[str, ...]) -> None:
    supported = _CHOICE_COMPATIBILITY.get(group)
    if supported is not None and (len(values) != len(supported) or set(values) != supported):
        raise ValueError(f"Unsupported changes to compatibility-constrained choice group {group!r}.")


def _require(name: str) -> Path:
    p = _DATA_DIR / name
    if not p.exists():
        raise FileNotFoundError(
            f"Category master data file missing: {p}. Run category_to_parquet.py against "
            f"shared/master-data/category/tender_tool_category_master.xlsx to regenerate it. "
            f"This module intentionally fails loudly rather than falling back to stale "
            f"hardcoded lists."
        )
    return p


@lru_cache(maxsize=1)
def _fields_df() -> pd.DataFrame:
    return pd.read_parquet(_require("category_fields.parquet"))


@lru_cache(maxsize=1)
def _detail_fields_df() -> pd.DataFrame:
    return pd.read_parquet(_require("category_detail_fields.parquet"))


@lru_cache(maxsize=1)
def _dropdowns_df() -> pd.DataFrame:
    return pd.read_parquet(_require("category_dropdowns.parquet"))


@lru_cache(maxsize=1)
def _keyed_caps_df() -> pd.DataFrame:
    return pd.read_parquet(_require("category_keyed_caps.parquet"))


@lru_cache(maxsize=1)
def _cross_field_rules_df() -> pd.DataFrame:
    return pd.read_parquet(_require("category_cross_field_rules.parquet"))


def reload_all() -> None:
    """Call after regenerating the parquet files in a long-running process (e.g. a dev
    session) to pick up edits without restarting the app."""
    _fields_df.cache_clear()
    _detail_fields_df.cache_clear()
    _dropdowns_df.cache_clear()
    _keyed_caps_df.cache_clear()
    _cross_field_rules_df.cache_clear()
    _options_cached.cache_clear()


# ---------------------------------------------------------------------------
# Fields
# ---------------------------------------------------------------------------
def fields_for(product_code: str, variant: Optional[str] = None) -> List[Dict[str, Any]]:
    """All Fields-sheet rows for a product, optionally filtered to a variant (rows with a
    blank variant apply to every variant, matching FieldSpec.applies_to_variant semantics)."""
    df = _fields_df()
    rows = df[df["product_code"] == product_code]
    if variant is not None:
        rows = rows[(rows["variant"].isna()) | (rows["variant"] == "") | (rows["variant"] == variant)]
    return rows.to_dict("records")


def detail_fields_for(product_group: str) -> List[Dict[str, Any]]:
    """product_group is 'GIP/TIP' or 'Extended Family Cover' per the DetailFields sheet."""
    df = _detail_fields_df()
    return df[df["product_group"] == product_group].to_dict("records")


# ---------------------------------------------------------------------------
# Dropdown options
# ---------------------------------------------------------------------------
@lru_cache(maxsize=None)
def _options_cached(group: str) -> Tuple[str, ...]:
    df = _dropdowns_df()
    sub = df[df["option_group"] == group]
    if sub.empty:
        raise KeyError(f"Unknown dropdown option_group: {group!r}. Check DropdownOptions "
                       f"sheet in tender_tool_category_master.xlsx.")
    if group in _CHOICE_COMPATIBILITY:
        order = pd.to_numeric(sub["sort_order"], errors="raise")
        if (order.isna().any() or (order < 0).any()
                or (order % 1 != 0).any() or order.duplicated().any()):
            raise ValueError(f"Invalid sort order for compatibility-constrained choice group {group!r}.")
        sub = sub.assign(sort_order=order)
    sub = sub.sort_values("sort_order")
    values = tuple(sub["value"].tolist())
    validate_choice_group(group, values)
    return values


def options(group: str) -> List[str]:
    """2026-09-10: backed by an lru_cache (_options_cached) - previously did a fresh pandas
    filter+sort on every single call, which adds up once several lidate several
    dropdown fields per keystroke. Always returns a fresh list (never the cached tuple
    itself) so a caller mutating the result can never corrupt the shared cache."""
    return list(_options_cached(group))


# ---------------------------------------------------------------------------
# Keyed caps (numeric bounds that vary by another field's value)
# ---------------------------------------------------------------------------
def ci_max_cover(product_option: str) -> Optional[float]:
    """Returns None (explicitly) if product_option is unrecognised — callers MUST treat a
    None here as 'raise a validation issue', per OpenItems #2, NOT as 'skip the cap check'."""
    df = _keyed_caps_df()
    sub = df[df["table_name"] == "CI_MAX_COVER"]
    match = sub[sub["col1"] == product_option]
    if match.empty:
        return None
    return float(match.iloc[0]["col2"])


def benefit_multiple_max(product_code: str) -> Optional[float]:
    df = _keyed_caps_df()
    sub = df[df["table_name"] == "BENEFIT_MULTIPLE_MAX"]
    match = sub[sub["col1"] == product_code]
    if match.empty:
        return None
    return float(match.iloc[0]["col2"])


def max_cover_cap(product_code: str) -> Optional[Tuple[float, bool]]:
    """Returns (cap, soft) where soft=True means 'warn, non-standard' not a hard error,
    matching products/rules.py's check_amount(soft=...) parameter exactly."""
    df = _keyed_caps_df()
    sub = df[df["table_name"] == "MAX_COVER_CAP"]
    match = sub[sub["col1"] == product_code]
    if match.empty:
        return None
    row = match.iloc[0]
    return float(row["col2"]), str(row["col3"]).strip().upper() == "TRUE"


_NRA_CUSTOM_LITERALS = {"custom", "custom nra"}


def is_valid_nra(value, giptip: bool = False) -> bool:
    """RESOLVED 2026-09-08 (OpenItems #1): NRA is discrete LIST validation in the live TT,
    not a typed numeric range. Confirmed via direct xlwings read: main NRA =
    'Input Lists'!$R$8:$R$19 (55-65 plus literal 'Custom'); GIP/TIP NRA =
    'Input Lists'!$AI$9:$AI$16 (55, 60-65 plus literal 'Custom NRA'). Use this instead of
    products/rules.py's old hardcoded NRA_MIN/MAX=40/75, which had no basis in the TT.

    Returns True if `value` (int, float, or the literal 'Custom'/'Custom NRA' string) is one
    of the real allowed options."""
    group = "NRA_CHOICES_GIPTIP" if giptip else "NRA_CHOICES"
    choices = options(group)
    return str(value).strip() in choices or (
        isinstance(value, (int, float)) and str(int(value)) in choices
    )


def nra_is_custom(value) -> bool:
    """RESOLVED 2026-09-08 (OpenItems #1b, business-confirmed): 'Custom'/'Custom NRA' is NOT
    a typed-value override on this cell — selecting it means NRA is instead entered PER-MEMBER
    on the census/member sheets. The category-level NRA field carries no numeric value at all
    once this is selected, so callers (e.g. products/*.py's validate_fields()) MUST branch on
    this and skip any numeric range check for NRA entirely when it's True — there is no bound
    to enforce here. Instead, validation responsibility moves to rules/member_data.py, which
    should confirm a per-member NRA column exists/is populated whenever any allocated category
    has Custom NRA selected (this is a NEW cross-sheet validation requirement — confirm
    member_data.py's current census validator actually covers it; it may not yet)."""
    return str(value).strip().lower() in _NRA_CUSTOM_LITERALS


def nra_choices(giptip: bool = False) -> List[str]:
    """The raw allowed NRA option list (numbers-as-strings plus the literal Custom marker),
    for populating a dropdown exactly as the TT shows it."""
    return options("NRA_CHOICES_GIPTIP" if giptip else "NRA_CHOICES")


# ---------------------------------------------------------------------------
# Premium Refund Option (PRO) — RESOLVED 2026-09-08 (OpenItems #11). Every PRO field is
# discrete-list except pro_loading, which remains a free-typed decimal with no confirmed cap.
# ---------------------------------------------------------------------------
def pro_options(field: str) -> List[str]:
    """field is one of: 'period', 'premium_definition', 'share_pct', 'pct_of_premium'.
    Raises KeyError for 'losses_carried_forward' (use options('YES_NO') directly) or
    'pro_loading' (no list validation exists in the TT for this field — see OpenItems #11)."""
    mapping = {
        "period": "PRO_PERIOD",
        "premium_definition": "PRO_PREMIUM_DEFINITION",
        "share_pct": "PRO_SHARE_PCT",
        "pct_of_premium": "PRO_PCT_OF_PREMIUM",
    }
    if field not in mapping:
        raise KeyError(f"pro_options() has no discrete list for {field!r} — "
                       f"see rules/category_master_data.py's PRO_TABLES section / OpenItems #11.")
    return options(mapping[field])


# ---------------------------------------------------------------------------
# Cross-field rules (informational — enabled_when logic itself still lives as Python
# lambdas in each product file; this is for audit/documentation lookups, e.g. an
# in-app "why is this field locked?" helper, not a replacement for FieldSpec.enabled_when)
# ---------------------------------------------------------------------------
def cross_field_rules_for(applies_to_contains: str) -> List[Dict[str, Any]]:
    df = _cross_field_rules_df()
    return df[df["applies_to"].str.contains(applies_to_contains, case=False, na=False)].to_dict("records")
