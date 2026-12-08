"""
orb_to_parquet.py

Converter: orb_master.xlsx -> orb_master_data.parquet

Mirrors the pyside6/tools/category_to_parquet.py pattern already established for
tender_tool_category_master.xlsx: this script is the ONLY thing that reads
shared/master-data/orb/orb_master.xlsx directly. Everything downstream
(pyside6/orb_master_data.py loader, pyside6/orb_details.py, pyside6/ui/detail_page.py)
reads the parquet, never the xlsx.

Run `python -m tools.orb_to_parquet` from pyside6/ whenever orb_master.xlsx is edited.

Output schema (single tidy/long table, one dedicated parquet file):
    record_type : 'field' | 'option'
    key         : field_key (record_type='field' only, else None)
    group       : option_group name (both record types; None for
                  numeric_free / conditional_dropdown field rows)
    order       : int position within the group (record_type='option' only)
    value       : option text (record_type='option') OR
                  kind value: 'dropdown' | 'conditional_dropdown' | 'numeric_free'
                  (record_type='field')
    label       : field label (record_type='field' only, else None)
    section     : field section (record_type='field' only, else None)
    notes       : free-text notes (both record types; live row refs etc.)
"""

from __future__ import annotations

import sys
from pathlib import Path

PYTHON_APP_ROOT = Path(__file__).resolve().parents[1]
if str(PYTHON_APP_ROOT) not in sys.path:
    sys.path.insert(0, str(PYTHON_APP_ROOT))

import pandas as pd
from openpyxl import load_workbook
from rules.shared_data_paths import ORB_MASTER_DATA_DIR

MASTER_XLSX = ORB_MASTER_DATA_DIR / "orb_master.xlsx"
OUT_PARQUET = ORB_MASTER_DATA_DIR / "orb_master_data.parquet"


def _load_fields(wb) -> pd.DataFrame:
    ws = wb["Fields"]
    header = [c.value for c in next(ws.iter_rows(min_row=1, max_row=1))]
    rows = []
    for row in ws.iter_rows(min_row=2, values_only=True):
        if row[0] is None:
            continue
        rec = dict(zip(header, row))
        rows.append(
            {
                "record_type": "field",
                "key": rec.get("field_key"),
                "group": rec.get("option_group") or None,
                "order": None,
                "value": rec.get("kind"),
                "label": rec.get("label"),
                "section": rec.get("section"),
                "notes": "; ".join(
                    x for x in [rec.get("live_row_ref"), rec.get("notes")] if x
                ),
            }
        )
    return pd.DataFrame(rows)


def _load_dropdown_options(wb) -> pd.DataFrame:
    ws = wb["DropdownOptions"]
    header = [c.value for c in next(ws.iter_rows(min_row=1, max_row=1))]
    columns: dict[str, list] = {h: [] for h in header if h}
    for row in ws.iter_rows(min_row=2, values_only=True):
        for h, v in zip(header, row):
            if not h:
                continue
            if v is None:
                continue
            # Skip the italic "PENDING" placeholder note used for the two
            # still-empty OPEN ITEM groups -- it is documentation, not data.
            if isinstance(v, str) and v.startswith("PENDING"):
                continue
            columns[h].append(v)

    rows = []
    for group_name, values in columns.items():
        for order, value in enumerate(values, start=1):
            rows.append(
                {
                    "record_type": "option",
                    "key": None,
                    "group": group_name,
                    "order": order,
                    "value": str(value),
                    "label": None,
                    "section": None,
                    "notes": None,
                }
            )
    return pd.DataFrame(rows)


def main() -> None:
    if not MASTER_XLSX.exists():
        raise FileNotFoundError(
            f"ORB master workbook missing: {MASTER_XLSX}. "
            "Run build_orb_master.py once to bootstrap it, or restore from "
            "the shared J: drive copy."
        )

    wb = load_workbook(MASTER_XLSX, data_only=True)
    fields_df = _load_fields(wb)
    options_df = _load_dropdown_options(wb)

    combined = pd.concat([fields_df, options_df], ignore_index=True)

    # Sanity checks -- fail loudly rather than silently writing a broken parquet.
    if fields_df.empty:
        raise ValueError("Fields sheet produced zero rows -- check orb_master.xlsx.")
    if options_df.empty:
        raise ValueError("DropdownOptions sheet produced zero rows -- check orb_master.xlsx.")

    dropdown_field_groups = set(
        fields_df.loc[fields_df["value"] == "dropdown", "group"].dropna()
    )
    available_groups = set(options_df["group"].unique())
    missing = dropdown_field_groups - available_groups
    if missing:
        raise ValueError(
            f"Field(s) reference option group(s) with zero options defined: {missing}"
        )

    combined.to_parquet(OUT_PARQUET, index=False)
    print(f"Wrote {OUT_PARQUET} ({len(combined)} rows: "
          f"{len(fields_df)} field rows, {len(options_df)} option rows)")


if __name__ == "__main__":
    main()
