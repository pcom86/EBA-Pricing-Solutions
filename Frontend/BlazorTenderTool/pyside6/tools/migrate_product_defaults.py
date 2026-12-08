"""Backfill missing workbook defaults from the unchanged Python reference products.

Dry-run by default. --apply requires --backup-dir and regenerates only category_fields
through the existing converter. Existing nonempty defaults are never overwritten.
Reconciles variant scopes and missing variant-default rows against Python FieldSpecs;
unmapped legacy fields are reported and left untouched. Run from pyside6/ with
`python -m tools.migrate_product_defaults`.
The workbook remains the editable runtime source.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import sys
import tempfile

import openpyxl

PYTHON_APP_ROOT = Path(__file__).resolve().parents[1]
REPOSITORY_ROOT = PYTHON_APP_ROOT.parent


def backfill(workbook, products):
    """Return an audit of missing cells populated from matching reference fields."""
    sheet = workbook["Fields"]
    headers = {cell.value: cell.column for cell in sheet[1]}
    required = ("product_code", "variant", "field_key", "default")
    if any(column not in headers for column in required):
        raise ValueError("Fields is missing a required product-default column.")
    by_code = {product.code: product for product in products}
    updates = []
    unmapped = []
    shared = []
    for row in range(2, sheet.max_row + 1):
        code = sheet.cell(row, headers["product_code"]).value
        key = sheet.cell(row, headers["field_key"]).value
        variant = sheet.cell(row, headers["variant"]).value
        if code is None and key is None:
            continue
        product = by_code.get(code)
        if product is None:
            unmapped.append({"row": row, "product_code": code, "field_key": key, "reason": "not a registry product"})
            continue
        matching = [field for field in product.fields if field.key == key]
        if len(matching) == 1 and (matching[0].variants is None or len(matching[0].variants) == 1):
            expected_variant = next(iter(matching[0].variants)) if matching[0].variants else None
            if variant != expected_variant:
                sheet.cell(row, headers["variant"]).value = expected_variant
                shared.append({"row": row, "product_code": code, "field_key": key,
                               "previous_variant": variant, "variant": expected_variant})
                variant = expected_variant
        category = product.new_for(variant)
        if not hasattr(category, key):
            unmapped.append({"row": row, "product_code": code, "field_key": key})
            continue
        cell = sheet.cell(row, headers["default"])
        value = getattr(category, key)
        if cell.value is not None or value is None or value == "":
            continue
        if not isinstance(value, (str, bool, int, float)):
            raise ValueError(f"Unsupported reference default type in Fields row {row}.")
        cell.value = value
        updates.append({"row": row, "product_code": code, "field_key": key, "variant": variant})
    variants = add_variant_defaults(sheet, headers, products)
    return {"updated_cells": updates, "added_variant_rows": variants,
            "variant_scope_updates": shared, "unmapped_rows": unmapped}


def add_variant_defaults(sheet, headers, products):
    """Clone existing field metadata only for missing, explicitly declared variant defaults."""
    added = []
    identities = {
        (row[headers["product_code"] - 1], row[headers["field_key"] - 1], row[headers["variant"] - 1])
        for row in sheet.iter_rows(min_row=2, values_only=True)
    }
    for product in products:
        for field in product.fields:
            if not field.has_default or not field.variants:
                continue
            for variant in sorted(field.variants):
                identity = (product.code, field.key, variant)
                if identity in identities:
                    continue
                template = next((
                    list(row) for row in sheet.iter_rows(min_row=2, values_only=True)
                    if row[headers["product_code"] - 1] == product.code
                    and row[headers["field_key"] - 1] == field.key
                ), None)
                if template is None:
                    raise ValueError(f"No master field metadata for {product.code}/{field.key}.")
                template[headers["variant"] - 1] = variant
                template[headers["default"] - 1] = field.default
                sheet.append(template)
                identities.add(identity)
                added.append({"row": sheet.max_row, "product_code": product.code,
                              "field_key": field.key, "variant": variant})
    return added


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def apply(workbook, audit, backup_directory):
    from tools import category_to_parquet
    import pandas as pd
    from rules.shared_data_paths import CATEGORY_MASTER_DATA_DIR

    sources = (
        CATEGORY_MASTER_DATA_DIR / "tender_tool_category_master.xlsx",
        CATEGORY_MASTER_DATA_DIR / "category_fields.parquet",
    )
    backup_directory.mkdir(parents=True, exist_ok=False)
    audit["before"] = {path.name: sha(path) for path in sources}
    for path in sources:
        shutil.copy2(path, backup_directory / path.name)
    with tempfile.TemporaryDirectory(prefix="tt-product-defaults-") as directory:
        staging = Path(directory)
        workbook.save(staging / sources[0].name)
        reloaded = openpyxl.load_workbook(staging / sources[0].name, data_only=True)
        try:
            regenerated = category_to_parquet.convert_fields(reloaded, staging)
        finally:
            reloaded.close()
        original = pd.read_parquet(sources[1])
        pd.testing.assert_frame_equal(
            original.drop(columns=["default", "variant"]),
            regenerated.iloc[:len(original)].drop(columns=["default", "variant"]),
            check_dtype=False,
        )
        populated = original["default"].notna()
        pd.testing.assert_series_equal(
            original.loc[populated, "default"], regenerated.iloc[:len(original)].loc[populated, "default"],
            check_dtype=False,
        )
        try:
            for path in sources:
                shutil.copyfile(staging / path.name, path)
        except OSError:
            for path in sources:
                shutil.copyfile(backup_directory / path.name, path)
            raise
    audit["after"] = {path.name: sha(path) for path in sources}
    (backup_directory / "audit.json").write_text(json.dumps(audit, indent=2), encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--apply", action="store_true")
    parser.add_argument("--backup-dir", type=Path)
    args = parser.parse_args()
    if args.apply and args.backup_dir is None:
        parser.error("--apply requires a new --backup-dir")
    sys.path.insert(0, str(PYTHON_APP_ROOT))
    from products import PRODUCTS
    from rules.shared_data_paths import CATEGORY_MASTER_DATA_DIR

    workbook = openpyxl.load_workbook(
        CATEGORY_MASTER_DATA_DIR / "tender_tool_category_master.xlsx")
    try:
        audit = backfill(workbook, PRODUCTS)
        audit["reference_sources"] = {
            str(path.relative_to(REPOSITORY_ROOT)): sha(path)
            for path in sorted([
                *(PYTHON_APP_ROOT / "products").glob("*.py"),
                CATEGORY_MASTER_DATA_DIR / "field_defaults.parquet",
                CATEGORY_MASTER_DATA_DIR / "category_dropdowns.parquet",
                CATEGORY_MASTER_DATA_DIR / "category_keyed_caps.parquet",
            ])
        }
        if args.apply and (audit["updated_cells"] or audit["added_variant_rows"] or audit["variant_scope_updates"]):
            apply(workbook, audit, args.backup_dir.resolve())
        print(json.dumps({
            "applied": args.apply, "updates": len(audit["updated_cells"]),
            "added_variant_rows": audit["added_variant_rows"],
            "variant_scope_updates": audit["variant_scope_updates"],
            "unmapped_rows": audit["unmapped_rows"],
        }, indent=2))
    finally:
        workbook.close()


if __name__ == "__main__":
    main()
