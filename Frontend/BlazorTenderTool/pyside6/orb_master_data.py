"""
pyside6/orb_master_data.py

Parquet-backed loader for ORB (Optional Retirement/Risk Benefit) field
metadata and dropdown option lists. INPUT-SIDE ONLY -- no pricing logic.

Mirrors pyside6/rules/category_master_data.py's convention: this module reads
ONLY orb_master_data.parquet (produced by pyside6/tools/orb_to_parquet.py from
orb_master.xlsx) -- it never hardcodes option text and fails loudly if the
parquet is missing or malformed, rather than silently falling back to an
empty/guessed list.

Confirmed against the live Combined Tech Tool (Combined Tech Tool_17_09.xlsb),
sheet 'ORB - Benefits' + 'Input Lists', audited 2026-10-02.
"""

from __future__ import annotations

from pathlib import Path
from typing import Dict, List, Optional

import pandas as pd
from rules.shared_data_paths import ORB_MASTER_DATA_DIR

_PARQUET_PATH = ORB_MASTER_DATA_DIR / "orb_master_data.parquet"


def _require() -> Path:
    if not _PARQUET_PATH.exists():
        raise FileNotFoundError(
            f"ORB master data file missing: {_PARQUET_PATH}. "
            "Run pyside6/tools/orb_to_parquet.py against orb_master.xlsx to regenerate it."
        )
    return _PARQUET_PATH


def _load() -> pd.DataFrame:
    return pd.read_parquet(_require())


_df = _load()
_fields_df = _df[_df["record_type"] == "field"].set_index("key")
_options_df = _df[_df["record_type"] == "option"].sort_values("order")

# field_key -> {"kind", "option_group", "label", "section", "notes"}
FIELD_INFO: Dict[str, dict] = {
    key: {
        "kind": row["value"],
        "option_group": row["group"],
        "label": row["label"],
        "section": row["section"],
        "notes": row["notes"],
    }
    for key, row in _fields_df.iterrows()
}

# option_group -> ordered list of option text
GROUPS: Dict[str, List[str]] = {
    group: list(sub["value"])
    for group, sub in _options_df.groupby("group", sort=False)
}

# Conditional-dropdown resolution for the 5 fields gated on rand_or_multiple
# (max_total_flex_cover, max_on_joining, max_at_anniversary, max_life_event,
# increments_offered). Confirmed via live TT data-validation formulas:
#   rand_or_multiple == "Rand Amount" -> RAND_AMOUNT_OPTIONS
#   rand_or_multiple == "Multiple"    -> MULTIPLE_OPTIONS
_CONDITIONAL_GROUP_BY_RAND_OR_MULTIPLE: Dict[str, str] = {
    "Rand Amount": "RAND_AMOUNT_OPTIONS",
    "Multiple": "MULTIPLE_OPTIONS",
}


def options(field_key: str) -> List[str]:
    """Return the dropdown option list for a plain `dropdown`-kind field.

    Raises KeyError if the field is unknown, and ValueError if the field
    exists but is not a plain dropdown (e.g. it's `conditional_dropdown`
    or `numeric_free` -- use conditional_options() or treat as a spin box
    instead).
    """
    if field_key not in FIELD_INFO:
        raise KeyError(f"Unknown ORB field: {field_key!r}")
    info = FIELD_INFO[field_key]
    if info["kind"] != "dropdown":
        raise ValueError(
            f"Field {field_key!r} is kind={info['kind']!r}, not a plain "
            "dropdown -- call conditional_options() for conditional_dropdown "
            "fields, or treat as a free-numeric spin box for numeric_free."
        )
    group = info["option_group"]
    if group not in GROUPS:
        raise KeyError(f"Field {field_key!r} references undefined option group {group!r}")
    return GROUPS[group]


def conditional_options(field_key: str, rand_or_multiple_value: Optional[str]) -> List[str]:
    """Return the dropdown option list for a `conditional_dropdown` field,
    given the current value of that category/product's `rand_or_multiple`
    field. Fails loudly (ValueError) if rand_or_multiple_value is None/blank
    or not one of the two confirmed live values, and RuntimeError if the
    resolved group has zero options populated (defensive only -- both
    RAND_AMOUNT_OPTIONS (200 entries) and MULTIPLE_OPTIONS (150 entries)
    were populated from the live TT and verified working as of 2026-10-02).
    """
    if field_key not in FIELD_INFO:
        raise KeyError(f"Unknown ORB field: {field_key!r}")
    info = FIELD_INFO[field_key]
    if info["kind"] != "conditional_dropdown":
        raise ValueError(f"Field {field_key!r} is kind={info['kind']!r}, not conditional_dropdown")
    if rand_or_multiple_value not in _CONDITIONAL_GROUP_BY_RAND_OR_MULTIPLE:
        raise ValueError(
            f"Unexpected rand_or_multiple value {rand_or_multiple_value!r}; "
            f"expected one of {list(_CONDITIONAL_GROUP_BY_RAND_OR_MULTIPLE)}"
        )
    group = _CONDITIONAL_GROUP_BY_RAND_OR_MULTIPLE[rand_or_multiple_value]
    values = GROUPS.get(group, [])
    if not values:
        raise RuntimeError(
            f"Option group {group!r} has zero entries populated -- this should "
            "not happen (RAND_AMOUNT_OPTIONS/MULTIPLE_OPTIONS were populated "
            "and verified as of 2026-10-02). Check orb_master.xlsx's "
            f"DropdownOptions!{group} column and re-run pyside6/tools/orb_to_parquet.py."
        )
    return values


def is_numeric_free(field_key: str) -> bool:
    """True if the field is confirmed free-typed numeric with no live-TT
    validation and no cap (see orb_master.xlsx OpenItems ref #3)."""
    if field_key not in FIELD_INFO:
        raise KeyError(f"Unknown ORB field: {field_key!r}")
    return FIELD_INFO[field_key]["kind"] == "numeric_free"
