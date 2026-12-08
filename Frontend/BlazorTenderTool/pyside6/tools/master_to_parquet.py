"""
Converts shared/master-data/scheme/tender_tool_master_validations.xlsx into the Scheme
Parquets under shared/master-data/scheme/. The PySide-only cross_field_rules.parquet output
remains at the repository root.

Run this any time the master workbook is edited (new dropdown option, new field, changed
commission rate, new Doer/Checker, new industry mapping, etc.) to regenerate the parquet
files the app actually reads at runtime.

Usage (from pyside6/):
    python -m tools.master_to_parquet
"""

import json
import sys
from pathlib import Path

PYTHON_APP_ROOT = Path(__file__).resolve().parents[1]
if str(PYTHON_APP_ROOT) not in sys.path:
    sys.path.insert(0, str(PYTHON_APP_ROOT))

from openpyxl import load_workbook
import polars as pl
from rules.shared_data_paths import REPOSITORY_ROOT, SCHEME_MASTER_DATA_DIR

ROOT = REPOSITORY_ROOT

MASTER_PATH = SCHEME_MASTER_DATA_DIR / "tender_tool_master_validations.xlsx"

CROSS_RULES_PARQUET = ROOT / "cross_field_rules.parquet"
OUTPUT_PARQUET = SCHEME_MASTER_DATA_DIR / "master_validation_list.parquet"
DOER_CHECKER_PARQUET = SCHEME_MASTER_DATA_DIR / "doer_checker.parquet"
INDUSTRY_MAP_PARQUET = SCHEME_MASTER_DATA_DIR / "industry_map.parquet"

wb = load_workbook(MASTER_PATH, data_only=True)

# ------------------------------------------------------------------
# 1. Read DropdownOptions -> {group_name: [options...]}
# ------------------------------------------------------------------
ws = wb["DropdownOptions"]
group_names = [ws.cell(row=1, column=c).value for c in range(1, ws.max_column + 1)
               if ws.cell(row=1, column=c).value]

# Find the "Option count:" footer label row first, so we know exactly where real data ends
# for EVERY column - this must be a row-number boundary, not a post-hoc list-length
# truncation, since short lists (e.g. YesNo) would otherwise pick up the footer
# label/formula value sitting several rows below their last real entry.
label_row = None
for r in range(1, ws.max_row + 1):
    if ws.cell(row=r, column=1).value == "Option count:":
        label_row = r
        break
last_data_row = (label_row - 1) if label_row else ws.max_row

dropdown_options = {}
for c, group in enumerate(group_names, start=1):
    values = []
    for r in range(2, last_data_row + 1):
        v = ws.cell(row=r, column=c).value
        if v is None:
            continue
        values.append(v)
    dropdown_options[group] = values

# ------------------------------------------------------------------
# 2. Read Fields sheet
# ------------------------------------------------------------------
ws = wb["Fields"]
headers = [ws.cell(row=1, column=c).value for c in range(1, ws.max_column + 1)]
records = []
for r in range(2, ws.max_row + 1):
    row_vals = [ws.cell(row=r, column=c).value for c in range(1, ws.max_column + 1)]
    if all(v is None for v in row_vals):
        continue
    row_dict = dict(zip(headers, row_vals))
    option_group = row_dict.get("Option Group")
    resolved_options = dropdown_options.get(option_group) if option_group else None
    records.append({
        "tt_row_ref": row_dict.get("TT Row (ref)"),
        "label": row_dict.get("Field Label"),
        "field_type": row_dict.get("Field Type"),
        "option_group": option_group,
        "resolved_options": json.dumps(resolved_options) if resolved_options else None,
        "min_value": str(row_dict.get("Min Value")) if row_dict.get("Min Value") is not None else None,
        "max_value": str(row_dict.get("Max Value")) if row_dict.get("Max Value") is not None else None,
        "depends_on": row_dict.get("Depends On"),
        "notes": row_dict.get("Notes"),
    })

fields_df = pl.DataFrame(records)

# ------------------------------------------------------------------
# 3. Read KeyedTables (Commission bands) -> nested JSON on the keyed_table field row
# ------------------------------------------------------------------
ws = wb["KeyedTables"]
commission_rows = []
r = 4  # data starts row 4 (row 3 = header, row 1 = title)
while True:
    country = ws.cell(row=r, column=1).value
    if country is None:
        break
    commission_rows.append({
        "country": country,
        "intermediary": ws.cell(row=r, column=2).value,
        "band": ws.cell(row=r, column=3).value,
        "rate": ws.cell(row=r, column=4).value,
        "threshold": ws.cell(row=r, column=5).value,
    })
    r += 1
commission_json = json.dumps(commission_rows)

fields_df = fields_df.with_columns(
    pl.when(pl.col("field_type") == "keyed_table")
    .then(pl.lit(commission_json))
    .otherwise(pl.col("resolved_options"))
    .alias("resolved_options")
)

# ------------------------------------------------------------------
# 4. Read CrossFieldRules
# ------------------------------------------------------------------
ws = wb["CrossFieldRules"]
cross_rules = []
for r in range(2, ws.max_row + 1):
    a = ws.cell(row=r, column=1).value
    if a is None:
        continue
    cross_rules.append({
        "field_a": a,
        "field_b": ws.cell(row=r, column=2).value,
        "rule_type": ws.cell(row=r, column=3).value,
        "description": ws.cell(row=r, column=4).value,
    })
cross_rules_df = pl.DataFrame(cross_rules) if cross_rules else pl.DataFrame(
    schema={"field_a": pl.Utf8, "field_b": pl.Utf8, "rule_type": pl.Utf8, "description": pl.Utf8})

# ------------------------------------------------------------------
# 5. Read DoerChecker (role, quote_type, name)
# ------------------------------------------------------------------
ws = wb["DoerChecker"]
doer_checker_rows = []
r = 5  # data starts row 5 (row 4 = header, rows 1-2 = title/note)
while True:
    role = ws.cell(row=r, column=1).value
    if role is None:
        break
    doer_checker_rows.append({
        "role": role,
        "quote_type": ws.cell(row=r, column=2).value,
        "name": ws.cell(row=r, column=3).value,
    })
    r += 1
doer_checker_df = pl.DataFrame(doer_checker_rows)

# ------------------------------------------------------------------
# 6. Read IndustryMap (short_code, primary, secondary)
# ------------------------------------------------------------------
ws = wb["IndustryMap"]
industry_rows = []
r = 4  # data starts row 4 (row 3 = header, row 1 = title)
while True:
    code = ws.cell(row=r, column=1).value
    if code is None:
        break
    industry_rows.append({
        "short_code": code,
        "primary_industry": ws.cell(row=r, column=2).value,
        "secondary_industry": ws.cell(row=r, column=3).value,
    })
    r += 1
industry_map_df = pl.DataFrame(industry_rows)

# ------------------------------------------------------------------
# 7. Write outputs
# ------------------------------------------------------------------
fields_df.write_parquet(OUTPUT_PARQUET)
print(f"Wrote {len(fields_df)} field records -> {OUTPUT_PARQUET}")

cross_rules_df.write_parquet(CROSS_RULES_PARQUET)
print(f"Wrote {len(cross_rules_df)} cross-field rules -> {CROSS_RULES_PARQUET}")

doer_checker_df.write_parquet(DOER_CHECKER_PARQUET)
print(f"Wrote {len(doer_checker_df)} doer/checker rows -> {DOER_CHECKER_PARQUET}")

industry_map_df.write_parquet(INDUSTRY_MAP_PARQUET)
print(f"Wrote {len(industry_map_df)} industry-map rows -> {INDUSTRY_MAP_PARQUET}")

print("\nDone. Restart / reload the app for changes to take effect.")
