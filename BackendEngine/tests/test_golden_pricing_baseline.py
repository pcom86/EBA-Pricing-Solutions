from __future__ import annotations

import json
import math
import os
from pathlib import Path
from typing import Any

import numpy as np
import polars as pl
import pytest

from gap_pricing_gui.quote_runner import price_quote


ABS_TOL = 1e-8
REL_TOL = 1e-11

TESTS_DIR = Path(__file__).resolve().parent
GOLDEN_DIR = TESTS_DIR / "golden" / "golden_test"
MANIFEST_PATH = GOLDEN_DIR / "manifest.json"
TOTALS_PATH = GOLDEN_DIR / "product_totals.json"

EXPECTED_PRODUCTS = (
    "gla",
    "lsdb",
    "ci",
    "spouse_gla",
    "spouse_lsdb",
    "terminal",
    "accident_death",
    "accident_disability",
    "dismemberment",
    "fc",
    "ext_fc",
    "gip",
    "tip",
    "educate_a_child",
)


def _load_json(path: Path) -> dict[str, Any]:
    with path.open("r", encoding="utf-8") as file:
        return json.load(file)


def _allowed_tolerance(expected: float) -> float:
    return max(ABS_TOL, abs(expected) * REL_TOL)


def _close(actual: float, expected: float) -> bool:
    if math.isnan(actual) and math.isnan(expected):
        return True
    if math.isinf(actual) or math.isinf(expected):
        return actual == expected
    return abs(actual - expected) <= _allowed_tolerance(expected)


def _row_identity(frame: pl.DataFrame, row_index: int) -> str:
    identity_columns = [
        column
        for column in (
            "member_no",
            "category_number",
            "category_name",
            "rate_card",
            "rate_card_name",
            "product",
        )
        if column in frame.columns
    ]

    parts = [f"row_index={row_index}"]
    for column in identity_columns:
        parts.append(f"{column}={frame[column][row_index]!r}")
    return ", ".join(parts)


def _series_equal(actual: pl.Series, expected: pl.Series) -> bool:
    try:
        return bool(actual.equals(expected, null_equal=True))
    except TypeError:
        return bool(actual.equals(expected))


def _compare_float_column(
    *,
    product: str,
    column: str,
    actual_frame: pl.DataFrame,
    expected_frame: pl.DataFrame,
) -> list[str]:
    actual_series = actual_frame[column].cast(pl.Float64, strict=False)
    expected_series = expected_frame[column].cast(pl.Float64, strict=False)

    actual_null = actual_series.is_null().to_numpy()
    expected_null = expected_series.is_null().to_numpy()

    errors: list[str] = []
    null_mismatches = np.flatnonzero(actual_null != expected_null)

    for raw_index in null_mismatches[:10]:
        row_index = int(raw_index)
        errors.append(
            f"{product}.{column}: null mismatch at {_row_identity(actual_frame, row_index)}; "
            f"actual={actual_series[row_index]!r}, expected={expected_series[row_index]!r}"
        )

    if len(null_mismatches) > 10:
        errors.append(
            f"{product}.{column}: {len(null_mismatches) - 10} additional null mismatches omitted"
        )

    valid_mask = ~(actual_null | expected_null)
    if not valid_mask.any():
        return errors

    actual_values = actual_series.fill_null(0.0).to_numpy().astype(np.float64, copy=False)
    expected_values = expected_series.fill_null(0.0).to_numpy().astype(np.float64, copy=False)

    actual_nan = np.isnan(actual_values)
    expected_nan = np.isnan(expected_values)

    nan_mismatch_mask = valid_mask & (actual_nan != expected_nan)
    nan_mismatches = np.flatnonzero(nan_mismatch_mask)

    for raw_index in nan_mismatches[:10]:
        row_index = int(raw_index)
        errors.append(
            f"{product}.{column}: NaN mismatch at {_row_identity(actual_frame, row_index)}; "
            f"actual={actual_values[row_index]!r}, expected={expected_values[row_index]!r}"
        )

    if len(nan_mismatches) > 10:
        errors.append(
            f"{product}.{column}: {len(nan_mismatches) - 10} additional NaN mismatches omitted"
        )

    comparable_mask = valid_mask & ~actual_nan & ~expected_nan
    if not comparable_mask.any():
        return errors

    differences = np.abs(actual_values - expected_values)
    tolerances = np.maximum(ABS_TOL, np.abs(expected_values) * REL_TOL)
    exact_equal = actual_values == expected_values

    numeric_mismatch_mask = comparable_mask & ~exact_equal & (differences > tolerances)
    numeric_mismatches = np.flatnonzero(numeric_mismatch_mask)

    for raw_index in numeric_mismatches[:10]:
        row_index = int(raw_index)
        errors.append(
            f"{product}.{column}: numeric mismatch at {_row_identity(actual_frame, row_index)}; "
            f"actual={actual_values[row_index]:.17g}, expected={expected_values[row_index]:.17g}, "
            f"abs_diff={differences[row_index]:.17g}, allowed={tolerances[row_index]:.17g}"
        )

    if len(numeric_mismatches) > 10:
        errors.append(
            f"{product}.{column}: {len(numeric_mismatches) - 10} additional numeric mismatches omitted"
        )

    return errors


def _compare_exact_column(
    *,
    product: str,
    column: str,
    actual_frame: pl.DataFrame,
    expected_frame: pl.DataFrame,
) -> list[str]:
    actual = actual_frame[column]
    expected = expected_frame[column]

    if _series_equal(actual, expected):
        return []

    actual_values = actual.to_list()
    expected_values = expected.to_list()

    errors: list[str] = []
    mismatch_count = 0

    for row_index, (actual_value, expected_value) in enumerate(
        zip(actual_values, expected_values, strict=True)
    ):
        values_equal = actual_value == expected_value
        if (
            isinstance(actual_value, float)
            and isinstance(expected_value, float)
            and math.isnan(actual_value)
            and math.isnan(expected_value)
        ):
            values_equal = True

        if values_equal:
            continue

        mismatch_count += 1
        if mismatch_count <= 10:
            errors.append(
                f"{product}.{column}: exact mismatch at {_row_identity(actual_frame, row_index)}; "
                f"actual={actual_value!r}, expected={expected_value!r}"
            )

    if mismatch_count > 10:
        errors.append(
            f"{product}.{column}: {mismatch_count - 10} additional exact mismatches omitted"
        )

    return errors


def _compare_frames(
    *,
    product: str,
    actual: pl.DataFrame,
    expected: pl.DataFrame,
    manifest_product: dict[str, Any],
) -> None:
    structural_errors: list[str] = []

    if actual.height != expected.height:
        structural_errors.append(
            f"{product}: row count differs; actual={actual.height}, expected={expected.height}"
        )

    if actual.columns != expected.columns:
        structural_errors.append(
            f"{product}: column order differs;\nactual={actual.columns}\nexpected={expected.columns}"
        )

    actual_schema = {column: str(dtype) for column, dtype in actual.schema.items()}
    expected_schema = {column: str(dtype) for column, dtype in expected.schema.items()}

    if actual_schema != expected_schema:
        structural_errors.append(
            f"{product}: schema differs;\nactual={actual_schema}\nexpected={expected_schema}"
        )

    manifest_schema = manifest_product["schema"]
    if expected_schema != manifest_schema:
        structural_errors.append(
            f"{product}: saved Parquet schema does not match manifest schema;\n"
            f"parquet={expected_schema}\nmanifest={manifest_schema}"
        )

    expected_rows = int(manifest_product["rows"])
    if expected.height != expected_rows:
        structural_errors.append(
            f"{product}: saved Parquet row count does not match manifest;\n"
            f"parquet={expected.height}, manifest={expected_rows}"
        )

    if structural_errors:
        pytest.fail("\n\n".join(structural_errors))

    errors: list[str] = []
    for column, dtype in expected.schema.items():
        if dtype in (pl.Float32, pl.Float64):
            errors.extend(
                _compare_float_column(
                    product=product,
                    column=column,
                    actual_frame=actual,
                    expected_frame=expected,
                )
            )
        else:
            errors.extend(
                _compare_exact_column(
                    product=product,
                    column=column,
                    actual_frame=actual,
                    expected_frame=expected,
                )
            )

    if errors:
        pytest.fail("\n".join(errors))


@pytest.fixture(scope="session")
def manifest() -> dict[str, Any]:
    assert MANIFEST_PATH.exists(), f"Missing golden manifest: {MANIFEST_PATH}"
    return _load_json(MANIFEST_PATH)


@pytest.fixture(scope="session")
def golden_totals() -> dict[str, Any]:
    assert TOTALS_PATH.exists(), f"Missing product totals: {TOTALS_PATH}"
    return _load_json(TOTALS_PATH)


@pytest.fixture(scope="session")
def priced_result():
    ctr_value = os.environ.get("GAP_GOLDEN_CTR", "").strip()
    if not ctr_value:
        pytest.fail("GAP_GOLDEN_CTR is not set. Set it to the certified golden_test.ctr path.")

    ctr_path = Path(ctr_value).expanduser().resolve()
    if not ctr_path.exists():
        pytest.fail(f"GAP_GOLDEN_CTR does not exist: {ctr_path}")

    return price_quote(str(ctr_path))


def test_golden_run_identity(priced_result, manifest: dict[str, Any]) -> None:
    source = manifest["source"]

    assert priced_result.scheme_name == source["scheme_name"]
    assert str(priced_result.quote_number) == str(source["quote_number"])
    assert tuple(priced_result.active_products) == EXPECTED_PRODUCTS
    assert tuple(source["active_products"]) == EXPECTED_PRODUCTS
    assert tuple(priced_result.per_product_results.keys()) == EXPECTED_PRODUCTS


def test_golden_aggregates(priced_result, golden_totals: dict[str, Any]) -> None:
    expected = golden_totals["aggregates"]
    actual = priced_result.aggregates

    assert set(actual) == set(expected)

    errors: list[str] = []
    for key in expected:
        actual_value = float(actual[key])
        expected_value = float(expected[key])

        if not _close(actual_value, expected_value):
            errors.append(
                f"{key}: actual={actual_value:.17g}, expected={expected_value:.17g}, "
                f"difference={actual_value - expected_value:.17g}, "
                f"allowed={_allowed_tolerance(expected_value):.17g}"
            )

    if errors:
        pytest.fail("\n".join(errors))


@pytest.mark.parametrize("product", EXPECTED_PRODUCTS)
def test_golden_product_frame(
    product: str,
    priced_result,
    manifest: dict[str, Any],
) -> None:
    expected_path = GOLDEN_DIR / "products" / f"{product}.parquet"
    assert expected_path.exists(), f"Missing golden product Parquet: {expected_path}"

    expected = pl.read_parquet(expected_path)
    actual = priced_result.per_product_results[product]

    _compare_frames(
        product=product,
        actual=actual,
        expected=expected,
        manifest_product=manifest["products"][product],
    )
