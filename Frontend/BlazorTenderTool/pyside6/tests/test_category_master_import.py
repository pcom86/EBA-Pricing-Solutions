from pathlib import Path
import hashlib
import json
import tempfile

import openpyxl
import pandas as pd

import _support as S
from tools import category_to_parquet
from tools.migrate_product_defaults import backfill


REPOSITORY_ROOT = S.REPOSITORY_ROOT
CATEGORY_DATA_DIR = S.SHARED_ROOT / "master-data" / "category"
CATEGORY_WORKBOOK = CATEGORY_DATA_DIR / "tender_tool_category_master.xlsx"


def test_category_import_maps_conversion_rule_from_master_data():
    workbook = openpyxl.load_workbook(
        CATEGORY_WORKBOOK,
        data_only=True,
    )
    with tempfile.TemporaryDirectory() as output:
        output_directory = Path(output)
        category_to_parquet.convert_dropdowns(workbook, output_directory)

        imported = pd.read_parquet(output_directory / "category_dropdowns.parquet")
    ci_options = imported[imported["option_group"] == "CI_PRODUCT_OPTIONS"]
    conversion_allowed = dict(
        zip(ci_options["value"], ci_options["allows_conversion"])
    )
    assert conversion_allowed["Cancer_Protect"] is False
    assert conversion_allowed["Core"] is True


def test_member_and_income_protection_choices_match_python_oracle():
    from rules import category_master_data as master
    from tools import build_category_master as bootstrap

    expected = {
        "DISABILITY_TYPES": [
            "Own Occ, Any Empl", "Own Occ, Own Empl", "Alt Occ, Any Empl",
            "Alt Occ, Own Empl", "Any Occ, Any Empl",
        ],
        "EXTENDED_DISABILITY_TYPES": ["Alt Occ, Any Empl", "Any Occ, Any Empl"],
        "INITIAL_PERIODS": [
            "6 months", "9 months", "12 months", "15 months",
            "18 months", "21 months", "24 months",
        ],
        "YES_NO": ["No", "Yes"],
        "WAIVER_PCT_SPECIFIED": ["N/A", "Same For All", "As Per Data"],
        "HCC_PAYMENT_PERIODS": ["12", "24"],
        "PAYMENT_TYPES": ["As Per Member Data", "Nominal Amount"],
        "ESCALATION_TYPES_HCC": ["Same as Core", "Indemnify", "Other"],
        "MEMBER_GENDER": ["M", "F"],
        "MEMBER_STATUS": ["A", "DB", "P", "IH", "S"],
        "MEMBER_JUDGEMENT": ["Allow", "Investigate"],
    }
    workbook = openpyxl.load_workbook(CATEGORY_WORKBOOK, data_only=True)
    with tempfile.TemporaryDirectory() as output:
        output_directory = Path(output)
        imported = category_to_parquet.convert_dropdowns(workbook, output_directory)
        detail = category_to_parquet.convert_detail_fields(workbook, output_directory)

    committed = pd.read_parquet(CATEGORY_DATA_DIR / "category_dropdowns.parquet")
    for group, values in expected.items():
        converted_values = imported[imported.option_group == group].sort_values("sort_order").value.tolist()
        committed_values = committed[committed.option_group == group].sort_values("sort_order").value.tolist()
        assert converted_values == values, group
        assert committed_values == values, group
        assert master.options(group) == values, group
        assert bootstrap.DROPDOWNS[group] == values, group
    extended = detail[
        (detail.product_group == "GIP/TIP")
        & (detail.sub_block == "extended")
        & (detail.field_key == "disability_type")
    ]
    assert extended.option_group.tolist() == ["EXTENDED_DISABILITY_TYPES"]


def test_category_import_preserves_column_positions_after_blank_headers():
    workbook = openpyxl.load_workbook(CATEGORY_WORKBOOK, data_only=True)
    sheet = workbook["DropdownOptions"]
    column = sheet.max_column + 2
    sheet.cell(1, column, "SYNTHETIC_GAP")
    sheet.cell(2, column, "synthetic value")
    with tempfile.TemporaryDirectory() as output:
        imported = category_to_parquet.convert_dropdowns(workbook, Path(output))
    assert imported[imported.option_group == "SYNTHETIC_GAP"].value.tolist() == ["synthetic value"]


def test_category_import_rejects_missing_required_choice_group():
    from unittest import TestCase

    workbook = openpyxl.load_workbook(CATEGORY_WORKBOOK, data_only=True)
    sheet = workbook["DropdownOptions"]
    header = next(cell for cell in sheet[1] if cell.value == "MEMBER_GENDER")
    header.value = "UNSUPPORTED_REPLACEMENT"
    with tempfile.TemporaryDirectory() as output:
        output_directory = Path(output)
        with TestCase().assertRaisesRegex(ValueError, "missing required choice group.*MEMBER_GENDER"):
            category_to_parquet.convert_dropdowns(workbook, output_directory)
        assert not (output_directory / "category_dropdowns.parquet").exists()


def test_category_import_rejects_unsupported_choice_changes():
    from unittest import TestCase

    for group, value in (("MEMBER_GENDER", "X"), ("MEMBER_STATUS", "OTHER")):
        workbook = openpyxl.load_workbook(CATEGORY_WORKBOOK, data_only=True)
        sheet = workbook["DropdownOptions"]
        column = next(cell.column for cell in sheet[1] if cell.value == group)
        sheet.cell(8, column, value)
        with tempfile.TemporaryDirectory() as output:
            output_directory = Path(output)
            with TestCase().assertRaisesRegex(ValueError, "Unsupported changes"):
                category_to_parquet.convert_dropdowns(workbook, output_directory)
            assert not (output_directory / "category_dropdowns.parquet").exists()


def test_unrelated_dropdown_records_match_pre_migration_baseline():
    changed = {
        "INITIAL_PERIODS", "WAIVER_PCT_SPECIFIED", "PAYMENT_TYPES", "ESCALATION_TYPES_HCC",
        "EXTENDED_DISABILITY_TYPES", "HCC_PAYMENT_PERIODS", "MEMBER_GENDER",
        "MEMBER_STATUS", "MEMBER_JUDGEMENT",
    }
    data = pd.read_parquet(CATEGORY_DATA_DIR / "category_dropdowns.parquet")
    rows = [
        (row.option_group, row.value, int(row.sort_order), bool(row.allows_conversion))
        for row in data.itertuples(index=False) if row.option_group not in changed
    ]
    payload = json.dumps(rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    assert len(rows) == 263
    assert hashlib.sha256(payload).hexdigest() == "37b83bd0c9c11e247f136bc59fa98258cad6e384d03c01f002e446f266471e4f"
    detail = pd.read_parquet(CATEGORY_DATA_DIR / "category_detail_fields.parquet")
    changed_detail = ((detail.product_group == "GIP/TIP") & (detail.sub_block == "extended")
                      & (detail.field_key == "disability_type"))
    unchanged = detail.loc[~changed_detail]
    assert len(unchanged) == 32
    digest = hashlib.sha256(unchanged.to_json(orient="split", force_ascii=False).encode("utf-8")).hexdigest()
    assert digest == "4870c7b682bfe9527558c2e30a2a920a6dfa2d8576e5bfb27da898feaf3f3626"


def test_gip_tip_invalid_period_message_matches_the_python_oracle():
    from benefits.benefit_details import GIPTIPBenefit
    from products.rules import check_benefit_details

    benefit = GIPTIPBenefit()
    benefit.initial.initial_period = "36 months"
    expected = "Must be one of: 6 months, 9 months, 12 months, 15 months, 18 months, 21 months, 24 months."
    for code in ("GIP", "TIP"):
        issues = check_benefit_details(code, benefit, 0)
        assert [issue.message for issue in issues if issue.field == "initial.initial_period"] == [expected]


def test_choice_compatibility_rejects_removed_and_unsupported_values():
    from unittest import TestCase
    from unittest.mock import patch
    from rules import category_master_data as master

    original = pd.read_parquet(CATEGORY_DATA_DIR / "category_dropdowns.parquet")
    removed = original[~((original.option_group == "MEMBER_GENDER") & (original.value == "F"))]
    extra = pd.concat([original, pd.DataFrame([{
        "option_group": "MEMBER_STATUS", "value": "OTHER", "sort_order": 99,
        "allows_conversion": True,
    }])], ignore_index=True)
    duplicate_order = original.copy()
    duplicate_order.loc[
        (duplicate_order.option_group == "MEMBER_GENDER") & (duplicate_order.value == "F"),
        "sort_order",
    ] = 0
    try:
        for data, group in ((removed, "MEMBER_GENDER"), (extra, "MEMBER_STATUS")):
            with patch.object(master, "_dropdowns_df", return_value=data):
                master._options_cached.cache_clear()
                with TestCase().assertRaisesRegex(ValueError, "Unsupported changes"):
                    master.options(group)
        with patch.object(master, "_dropdowns_df", return_value=duplicate_order):
            master._options_cached.cache_clear()
            with TestCase().assertRaisesRegex(ValueError, "Invalid sort order"):
                master.options("MEMBER_GENDER")
    finally:
        master._options_cached.cache_clear()


def test_domain_product_classes_do_not_hardcode_conversion_option():
    product_directory = (
        REPOSITORY_ROOT / "dotnet" / "TenderTool.Domain" / "Products"
    )
    offenders = [
        path.name
        for path in product_directory.rglob("*.cs")
        if "Cancer_Protect" in path.read_text(encoding="utf-8")
    ]
    assert offenders == []


def test_default_backfill_is_idempotent_and_preserves_existing_values():
    from types import SimpleNamespace

    workbook = openpyxl.Workbook()
    sheet = workbook.active
    sheet.title = "Fields"
    sheet.append(["product_code", "variant", "field_key", "default"])
    sheet.append(["Synthetic", None, "amount", None])
    sheet.append(["Synthetic", None, "existing", "administrator value"])
    sheet.append(["Synthetic", None, "disabled", None])
    product = SimpleNamespace(code="Synthetic", fields=[], new_for=lambda variant: SimpleNamespace(
        amount=12.5, existing="reference value", disabled=False))

    first = backfill(workbook, [product])
    second = backfill(workbook, [product])

    assert len(first["updated_cells"]) == 2
    assert second["updated_cells"] == []
    assert sheet.cell(2, 4).value == 12.5
    assert sheet.cell(3, 4).value == "administrator value"
    assert sheet.cell(4, 4).value is False


def test_default_backfill_reports_unmapped_rows_and_rejects_missing_schema():
    from types import SimpleNamespace
    from unittest import TestCase

    workbook = openpyxl.Workbook()
    sheet = workbook.active
    sheet.title = "Fields"
    sheet.append(["product_code", "variant", "field_key", "default"])
    sheet.append(["Synthetic", None, "unmapped", None])
    product = SimpleNamespace(code="Synthetic", fields=[], new_for=lambda variant: SimpleNamespace())
    assert len(backfill(workbook, [product])["unmapped_rows"]) == 1
    assert backfill(workbook, [])["unmapped_rows"][0]["reason"] == "not a registry product"
    assert sheet.cell(2, 4).value is None
    sheet.cell(1, 4).value = "wrong column"
    with TestCase().assertRaisesRegex(ValueError, "missing a required"):
        backfill(workbook, [product])


def test_default_backfill_adds_missing_variant_defaults_without_changing_shared_metadata():
    from types import SimpleNamespace

    workbook = openpyxl.Workbook()
    sheet = workbook.active
    sheet.title = "Fields"
    sheet.append(["product_code", "variant", "field_key", "default", "label"])
    sheet.append(["Synthetic", "first", "amount", 2, "Editable master label"])
    field = SimpleNamespace(key="amount", has_default=True, variants={"second"}, default=3)
    first = SimpleNamespace(key="amount", has_default=True, variants={"first"}, default=2)
    product = SimpleNamespace(code="Synthetic", fields=[first, field],
                              new_for=lambda variant: SimpleNamespace(amount=3))

    audit = backfill(workbook, [product])

    assert len(audit["added_variant_rows"]) == 1
    assert list(sheet.values)[2] == ("Synthetic", "second", "amount", 3, "Editable master label")
    assert list(sheet.values)[1][3] == 2
    assert backfill(workbook, [product])["added_variant_rows"] == []


def test_default_backfill_preserves_shared_field_scope_from_reference_product():
    from types import SimpleNamespace

    workbook = openpyxl.Workbook()
    sheet = workbook.active
    sheet.title = "Fields"
    sheet.append(["product_code", "variant", "field_key", "default"])
    sheet.append(["Synthetic", "first", "shared", None])
    field = SimpleNamespace(key="shared", has_default=False, variants=None)
    product = SimpleNamespace(code="Synthetic", fields=[field],
                              new_for=lambda variant: SimpleNamespace(shared=False))

    audit = backfill(workbook, [product])

    assert len(audit["variant_scope_updates"]) == 1
    assert sheet.cell(2, 2).value is None
    assert backfill(workbook, [product])["variant_scope_updates"] == []
    field.variants = {"second"}
    backfill(workbook, [product])
    assert sheet.cell(2, 2).value == "second"
