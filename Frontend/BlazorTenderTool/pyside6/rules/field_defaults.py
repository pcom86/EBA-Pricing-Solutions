"""
rules/field_defaults.py
------------------------
Loader for the TT-audited blank-category default values
(shared/master-data/category/field_defaults.parquet).
Mirrors rules/category_master_data.py's contract: fails loudly at import time if the
parquet is missing, exposes one small lookup function that products/*.py calls to fill in
a FieldSpec's `default=` instead of hardcoding a bare literal inline.

2026-09-30 defaults audit: this file holds ONLY the fields confirmed, via a corrected
Product.new_for() scan (not new()) cross-checked against Combined Tech Tool_latest_aug_26
.xlsb's "Category Inputs - Default" sheet, to be genuinely MISSING a default or to have a
confirmed WRONG existing default (Dismemberment.benefit_multiple was 5.0, TT says 2.0).
Every other product's FieldSpec defaults were already correct from an earlier 2026-09-10
pass and are deliberately left untouched here - this file does not attempt to be a
complete restatement of every product's defaults, only the corrections.

USAGE (from a product file, e.g. products/fc.py):
    from rules import field_defaults as FD

    FieldSpec("primary_insured_person", ..., default=FD.default("FC", "primary_insured_person"))

For a variant-specific field (LSDB/CI/Education):
    FieldSpec("maximum_cover_amount", ..., variants={"accelerator"},
              default=FD.default("LSDB", "maximum_cover_amount", variant_key="accelerator"))

`default()` returns None (not _UNSET) if no row matches, so a caller that mistakenly looks
up a field not in this file gets an obvious None rather than silently reusing whatever
value happened to be in the parquet for a different key - the caller's own FieldSpec
default=None behaves identically to not passing default= at all (FieldSpec.has_default
checks against `_UNSET`, a distinct sentinel, not None) - so ALWAYS call FD.default() only
for keys confirmed present in the parquet; do not use its return value as a substitute for
checking has_default elsewhere.
"""
from __future__ import annotations

from pathlib import Path
from functools import lru_cache
from typing import Optional, Any

import pandas as pd
from rules.shared_data_paths import CATEGORY_MASTER_DATA_DIR

_PARQUET_NAME = "field_defaults.parquet"


def _require() -> Path:
    p = CATEGORY_MASTER_DATA_DIR / _PARQUET_NAME
    if not p.exists():
        raise FileNotFoundError(
            f"Field defaults file missing: {p}. This should be regenerated from the "
            f"2026-09-30 defaults audit against the live Combined Tech Tool if it is ever "
            f"lost. Intentionally fails loudly rather than silently falling back to a "
            f"blank/incorrect default."
        )
    return p


@lru_cache(maxsize=1)
def _df() -> pd.DataFrame:
    return pd.read_parquet(_require())


def _coerce(value: str, value_type: str) -> Any:
    if value_type == "num":
        f = float(value)
        return int(f) if f == int(f) else f
    if value_type == "bool":
        return str(value).strip().lower() in ("yes", "true", "y", "1")
    return value  # 'text' — used as-is (including numeric-looking strings like "40" for
                  # a field whose own FieldSpec choices are stored as strings)


def default(product_code: str, field_key: str, variant_key: Optional[str] = None) -> Optional[Any]:
    """Look up the TT-audited default for one product+field(+variant). Returns None if matches (e.g. the field's default was already correct and was never added here)."""
    df = _df()
    mask = (df["product_code"] == product_code) & (df["field_key"] == field_key)
    if variant_key is not None:
        mask &= (df["variant_key"] == variant_key)
    else:
        mask &= df["variant_key"].isna()
    matches = df[mask]
    if matches.empty:
        return None
    row = matches.iloc[0]
    return _coerce(row["default_value"], row["value_type"])
