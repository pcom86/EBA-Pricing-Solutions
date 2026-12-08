"""
category_to_parquet.py
-----------------------
Converts shared/master-data/category/tender_tool_category_master.xlsx into the Parquet files
the PySide6 app loads at startup.

Run from pyside6/ any time the shared category workbook is edited:
    python -m tools.category_to_parquet

Outputs under shared/master-data/category/:
    category_fields.parquet             <- Fields sheet
    category_detail_fields.parquet      <- DetailFields sheet
    category_dropdowns.parquet          <- DropdownOptions sheet plus field-level conversion
                                            eligibility derived from the Fields dependency
    category_keyed_caps.parquet         <- KeyedTables sheet's 4 tables, unioned with a
                                            'table_name' column so the loader can filter
    category_cross_field_rules.parquet  <- CrossFieldRules sheet
    category_open_items.parquet         <- OpenItems sheet, retained at the repository root
                                            pending a runtime-ownership decision

Fails loudly (raises) if the source workbook is missing or a sheet is missing/malformed,
matching the fail-loudly convention already used by pyside6/rules/scheme_master_data.py.
"""
import re
import sys
from pathlib import Path

PYTHON_APP_ROOT = Path(__file__).resolve().parents[1]
if str(PYTHON_APP_ROOT) not in sys.path:
    sys.path.insert(0, str(PYTHON_APP_ROOT))

import pandas as pd
import openpyxl
from rules import category_master_data as CMD
from rules.shared_data_paths import CATEGORY_MASTER_DATA_DIR, REPOSITORY_ROOT

SRC = CATEGORY_MASTER_DATA_DIR / "tender_tool_category_master.xlsx"
OPEN_ITEMS_OUTPUT = REPOSITORY_ROOT / "category_open_items.parquet"

REQUIRED_SHEETS = ["Fields", "DetailFields", "DropdownOptions", "KeyedTables",
                   "CrossFieldRules", "OpenItems"]


def _sheet_to_df(ws, header_row=1, stringify=True):
    rows = list(ws.iter_rows(values_only=True))
    header = rows[header_row - 1]
    data = rows[header_row:]
    df = pd.DataFrame(data, columns=header)
    # drop fully-empty rows (openpyxl sometimes reports trailing blank rows)
    df = df.dropna(how="all")
    if stringify:
        # These sheets are config/metadata tables with intentionally mixed per-cell types
        # (e.g. a 'default' column holding both 65 and "Multiple"). Storing everything as
        # a plain string keeps parquet writes simple and predictable; the loader
        # (rules/category_master_data.py) is responsible for parsing int/float per-field
        # based on that field's own 'kind'/'numtype' columns, not for pandas to guess.
        for col in df.columns:
            df[col] = df[col].apply(lambda v: None if v is None else str(v))
    return df


def load_workbook():
    if not SRC.exists():
        raise FileNotFoundError(
            f"{SRC} not found. Restore the shared category master workbook before conversion."
        )
    wb = openpyxl.load_workbook(SRC, data_only=True)
    missing = [s for s in REQUIRED_SHEETS if s not in wb.sheetnames]
    if missing:
        raise ValueError(f"{SRC} is missing required sheet(s): {missing}. "
                         f"Found: {wb.sheetnames}")
    return wb


def convert_fields(wb, output_dir=CATEGORY_MASTER_DATA_DIR):
    df = _sheet_to_df(wb["Fields"])
    output_path = output_dir / "category_fields.parquet"
    df.to_parquet(output_path, index=False)
    print(f"{output_path}: {len(df)} rows")
    return df


def convert_detail_fields(wb, output_dir=CATEGORY_MASTER_DATA_DIR):
    df = _sheet_to_df(wb["DetailFields"])
    output_path = output_dir / "category_detail_fields.parquet"
    df.to_parquet(output_path, index=False)
    print(f"{output_path}: {len(df)} rows")
    return df


def convert_dropdowns(wb, output_dir=CATEGORY_MASTER_DATA_DIR):
    """DropdownOptions is wide (one column per group). Melt to long format and attach
    conversion eligibility from the CI field dependency in the Fields sheet."""
    ws = wb["DropdownOptions"]
    rows = list(ws.iter_rows(values_only=True))
    header = [
        (index, group)
        for index, group in enumerate(rows[0])
        if group is not None and not str(group).startswith("<- self-check")
    ]
    conversion_rule = _conversion_rule(wb)
    long_rows = []
    for col_idx, group in header:
        order = 0
        for r in rows[1:]:
            if col_idx >= len(r):
                continue
            val = r[col_idx]
            if val is None or (isinstance(val, str) and val.startswith("=COUNTA")):
                continue
            if isinstance(val, str) and val.strip() == "":
                continue
            value = str(val)
            allows_conversion = (
                _evaluate_condition(conversion_rule, value)
                if group == "CI_PRODUCT_OPTIONS"
                else True
            )
            long_rows.append((group, value, order, allows_conversion))
            order += 1
    df = pd.DataFrame(
        long_rows,
        columns=["option_group", "value", "sort_order", "allows_conversion"],
    )
    if df.empty:
        raise ValueError("DropdownOptions produced zero rows after melting — check the sheet.")
    for group in CMD.choice_compatibility_groups():
        values = tuple(df.loc[df["option_group"] == group, "value"].tolist())
        if not values:
            raise ValueError(f"DropdownOptions missing required choice group {group!r}.")
        CMD.validate_choice_group(group, values)
    output_path = output_dir / "category_dropdowns.parquet"
    df.to_parquet(output_path, index=False)
    print(f"{output_path}: {len(df)} rows across {df['option_group'].nunique()} groups")
    return df


def _conversion_rule(wb):
    rows = list(wb["Fields"].iter_rows(values_only=True))
    matches = [
        row[14]
        for row in rows[1:]
        if row[0] == "CI"
        and row[3] == "include_conversion_option"
        and row[14] is not None
    ]
    if len(matches) != 1:
        raise ValueError(
            "Fields must define exactly one CI include_conversion_option dependency."
        )

    match = re.fullmatch(
        r"\s*([A-Za-z_]\w*)\s*(==|!=|=)\s*(.*?)\s*",
        str(matches[0]),
    )
    if match is None or match.group(1) != "product_option" or not match.group(3):
        raise ValueError(
            "CI include_conversion_option must use a product_option equality condition."
        )

    return match.group(2), match.group(3)


def _evaluate_condition(rule, value):
    operator, expected = rule
    equal = value == expected
    return equal if operator in ("=", "==") else not equal


def convert_keyed_caps(wb, output_dir=CATEGORY_MASTER_DATA_DIR):
    """KeyedTables has 4 stacked mini-tables with blank-row + bold-title separators.
    Re-parse by scanning for each table's own header row (openpyxl gives us cell values;
    we detect a table start whenever a row's first two cells look like known headers)."""
    ws = wb["KeyedTables"]
    rows = list(ws.iter_rows(values_only=True))

    tables = {
        ("product_option", "max_cover"): "CI_MAX_COVER",
        ("product", "benefit_multiple_max"): "BENEFIT_MULTIPLE_MAX",
        ("product", "max_cover", "soft_warn_not_hard_error"): "MAX_COVER_CAP",
        ("field", "validation_type", "option_group", "notes"): "NRA_RESOLUTION",
        ("field", "options_group", "notes"): "PRO_TABLES",
    }

    out = []
    i = 0
    while i < len(rows):
        row = rows[i]
        key = tuple(v for v in row if v is not None)
        matched_name = None
        for header_tuple, name in tables.items():
            if key == header_tuple:
                matched_name = name
                ncols = len(header_tuple)
                break
        if matched_name:
            j = i + 1
            while j < len(rows) and rows[j][0] is not None:
                data_row = rows[j][:ncols]
                out.append((matched_name,) + data_row)
                j += 1
            i = j
        else:
            i += 1

    if not out:
        raise ValueError("KeyedTables: no known sub-tables detected — sheet structure may have "
                         "changed; update the header-matching logic in convert_keyed_caps().")

    max_cols = max(len(r) for r in out)
    padded = [r + (None,) * (max_cols - len(r)) for r in out]
    colnames = ["table_name"] + [f"col{i}" for i in range(1, max_cols)]
    df = pd.DataFrame(padded, columns=colnames)
    for col in colnames[1:]:
        df[col] = df[col].apply(lambda v: None if v is None else str(v))
    output_path = output_dir / "category_keyed_caps.parquet"
    df.to_parquet(output_path, index=False)
    print(f"{output_path}: {len(df)} rows across {df['table_name'].nunique()} tables")
    return df


def convert_cross_field_rules(wb, output_dir=CATEGORY_MASTER_DATA_DIR):
    df = _sheet_to_df(wb["CrossFieldRules"])
    output_path = output_dir / "category_cross_field_rules.parquet"
    df.to_parquet(output_path, index=False)
    print(f"{output_path}: {len(df)} rows")
    return df


def convert_open_items(wb, output_path=OPEN_ITEMS_OUTPUT):
    df = _sheet_to_df(wb["OpenItems"])
    df.to_parquet(output_path, index=False)
    print(f"{output_path}: {len(df)} rows")
    return df


def main():
    wb = load_workbook()
    convert_fields(wb)
    convert_detail_fields(wb)
    convert_dropdowns(wb)
    convert_keyed_caps(wb)
    convert_cross_field_rules(wb)
    convert_open_items(wb)
    print("\nAll category reference Parquet files regenerated successfully.")


if __name__ == "__main__":
    try:
        main()
    except Exception as e:
        print(f"CONVERSION FAILED: {e}", file=sys.stderr)
        sys.exit(1)
