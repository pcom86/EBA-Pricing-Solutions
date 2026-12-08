from __future__ import annotations

from dataclasses import replace
import math

import polars as pl
import pytest

from pricing_engine import engine
from pricing_engine.engine import build_context
from pricing_engine.recipes import RECIPES

from .golden_pricing_fixtures import (
    golden_ctr,
    golden_priced_result,
    pricing_bundles,
)


AGE_EPSILON = 1e-6
STABLE_MEMBER_COLUMNS = (
    "category_number",
    "age",
    "ceasing_age",
    "nra_final",
    "age_nb",
    "annual_salary",
    "monthly_salary",
    "gender",
    "date_of_birth",
    "waiver",
    "hcc_waiver",
)


def _sort_member_candidates(frame: pl.DataFrame) -> pl.DataFrame:
    columns = [column for column in STABLE_MEMBER_COLUMNS if column in frame.columns]
    return frame.sort(columns)


def _prepared_product(product, ctr, assumptions):
    ctx = build_context(ctr, assumptions)
    recipe = RECIPES[product]
    members = engine._load_and_index_members(product, ctr, recipe, ctx)
    return engine._attach_categories_and_eligibility(
        members, product, recipe, ctr, ctx
    )[0]


def _context_with_scheme(ctr, assumptions, **scheme_changes):
    scheme = replace(ctr.scheme, **scheme_changes)
    return build_context(replace(ctr, scheme=scheme), assumptions)


def _premium_rows(product, frame, categories, context, basis, assumptions):
    return engine._compute_premiums(
        frame,
        RECIPES[product],
        basis.for_product(product),
        assumptions.for_product(product),
        context,
        categories,
    )


def _row_variants(row, updates):
    return pl.concat(
        [
            row.with_columns(
                pl.lit(index + 1).alias("member_no"),
                *[
                    pl.lit(value).alias(column)
                    for column, value in values.items()
                ],
            )
            for index, values in enumerate(updates)
        ],
        how="vertical_relaxed",
    )


@pytest.fixture(scope="module")
def prepared_boundary_inputs(golden_ctr, pricing_bundles):
    _, assumptions = pricing_bundles
    return {
        product: _prepared_product(product, golden_ctr, assumptions)
        for product in ("gip", "tip")
    }


@pytest.mark.parametrize("product", ("gip", "tip"))
def test_product_active_boundary_matrix(
    product: str,
    golden_ctr,
    golden_priced_result,
    pricing_bundles,
    prepared_boundary_inputs,
) -> None:
    basis, assumptions = pricing_bundles
    prepared = prepared_boundary_inputs[product]
    candidates = golden_priced_result.per_product_results[product].filter(
        pl.col("product_active")
        & (pl.col("basic_technical_premium") > 0)
        & (pl.col("total_cover") > 0)
        & (pl.col("age") >= 16)
        & (pl.col("age") <= pl.col("ceasing_age"))
        & (pl.col("ceasing_age") > 16 + AGE_EPSILON)
    )
    assert candidates.height, (
        f"No positively priced, eligible {product} member is available for boundary checks"
    )
    member_no = _sort_member_candidates(candidates)["member_no"][0]
    row = prepared.filter(pl.col("member_no") == member_no)
    assert row.height == 1, (
        f"Expected one prepared {product} row for member {member_no}, got {row.height}"
    )
    category = int(row["category_number"][0])
    ceasing_age = float(row["ceasing_age"][0])

    waiting_field = f"{product}_waiting_period"
    waiting_periods = dict(getattr(golden_ctr.scheme, waiting_field))
    waiting_periods[category] = None
    context = _context_with_scheme(
        golden_ctr,
        assumptions,
        **{waiting_field: waiting_periods},
    )

    ages = (
        (16.0 - AGE_EPSILON, False),
        (16.0, True),
        (16.0 + AGE_EPSILON, True),
        (ceasing_age - AGE_EPSILON, True),
        (ceasing_age, True),
        (ceasing_age + AGE_EPSILON, False),
    )
    variants = [
        {
            "age": age,
            "product_active": True,
        }
        for age, _ in ages
    ]

    priced = _premium_rows(
        product,
        _row_variants(row, variants),
        {},
        context,
        basis,
        assumptions,
    )

    expected_active = [included for _, included in ages]
    assert priced["product_active"].to_list() == expected_active, (
        f"{product} age eligibility did not honor the inclusive 16/ceasing-age limits"
    )
    inactive = priced.filter(~pl.col("product_active"))
    assert inactive["total_annual_premium"].sum() == 0.0
    assert inactive["total_cover"].sum() == 0.0


def test_gip_conversion_age_cap_is_inclusive(
    golden_ctr,
    pricing_bundles,
    golden_priced_result,
    prepared_boundary_inputs,
) -> None:
    basis, assumptions = pricing_bundles
    prepared = prepared_boundary_inputs["gip"]
    eligible_categories = [
        category
        for category, selection
        in golden_ctr.scheme.gip_include_conversion_option.items()
        if selection == "Yes"
    ]
    priced_candidates = golden_priced_result.per_product_results["gip"].filter(
        pl.col("product_active")
        & pl.col("category_number").is_in(eligible_categories)
        & (pl.col("age") >= 16)
        & (pl.col("age") <= pl.col("ceasing_age"))
        & (pl.col("total_cover") > 0)
        & (pl.col("co_premium") > 0)
    )
    priced_candidates = _sort_member_candidates(priced_candidates)
    assert priced_candidates.height, (
        "No eligible, positively priced GIP member with a conversion option is available"
    )
    member_no = priced_candidates["member_no"][0]
    row = prepared.filter(pl.col("member_no") == member_no)
    assert row.height == 1, (
        f"Expected one prepared GIP row for member {member_no}, got {row.height}"
    )
    category = int(row["category_number"][0])

    limits = assumptions.tables["product_limits"].filter(
        (pl.col("product") == "gip")
        & pl.col("param_name").is_in(
            ["max_co_age", "withdrawal_only_pre_nra_cap_years"]
        )
    )
    values = {
        entry["param_name"]: float(entry["param_value"])
        for entry in limits.iter_rows(named=True)
    }
    member_nra = int(round(float(row["nra_final"][0])))
    cutoff = min(
        member_nra - values["withdrawal_only_pre_nra_cap_years"],
        values["max_co_age"],
    )
    age_values = (int(cutoff) - 1, int(cutoff), int(cutoff) + 1)

    frame = _row_variants(
        row,
        [{"age_nb": age} for age in age_values],
    )
    include_conversion = dict(golden_ctr.scheme.gip_include_conversion_option)
    include_conversion[category] = "Yes"
    enabled_context = _context_with_scheme(
        golden_ctr,
        assumptions,
        gip_include_conversion_option=include_conversion,
    )
    enabled = _premium_rows(
        "gip", frame, {}, enabled_context, basis, assumptions
    )

    assert enabled["co_premium"][0] > 0.0
    assert enabled["co_premium"][1] > 0.0, (
        "GIP conversion option should include a member exactly at its age cap"
    )
    assert enabled["co_premium"][2] == 0.0, (
        "GIP conversion option should exclude a member above its age cap"
    )


@pytest.mark.parametrize("product", ("gip", "tip"))
def test_zero_escalation_removes_escalation_premium(
    product: str,
    golden_ctr,
    golden_priced_result,
    pricing_bundles,
    prepared_boundary_inputs,
) -> None:
    basis, assumptions = pricing_bundles
    prepared = prepared_boundary_inputs[product]
    escalation_field = f"{product}_escalation_pct"
    escalation = dict(getattr(golden_ctr.scheme, escalation_field))
    priced = golden_priced_result.per_product_results[product]
    selected = None
    for category in sorted(escalation):
        if escalation[category] == 0:
            continue
        candidates = priced.filter(
            pl.col("product_active")
            & (pl.col("category_number") == category)
            & (pl.col("age") >= 16)
            & (pl.col("age") <= pl.col("ceasing_age"))
            & (pl.col("basic_technical_premium") > 0)
        )
        candidates = _sort_member_candidates(candidates)
        for candidate in candidates.iter_rows(named=True):
            if not math.isclose(
                float(candidate["basic_technical_premium"]),
                float(candidate["basic_excl_esc"]),
                rel_tol=1e-11,
                abs_tol=1e-8,
            ):
                selected = (category, candidate)
                break
        if selected is not None:
            break

    assert selected is not None, (
        f"No positively priced {product} member demonstrates nonzero escalation"
    )
    category, candidate = selected
    row = prepared.filter(pl.col("member_no") == candidate["member_no"])
    assert row.height == 1, (
        f"Expected one prepared {product} row for member "
        f"{candidate['member_no']}, got {row.height}"
    )

    escalation[category] = 0.0
    context = _context_with_scheme(
        golden_ctr,
        assumptions,
        **{escalation_field: escalation},
    )
    priced = _premium_rows(
        product,
        row,
        {},
        context,
        basis,
        assumptions,
    )

    assert float(priced["basic_technical_premium"][0]) > 0.0
    assert math.isclose(
        float(priced["basic_technical_premium"][0]),
        float(priced["basic_excl_esc"][0]),
        rel_tol=1e-11,
        abs_tol=1e-8,
    ), f"{product} zero escalation differs from its un-escalated premium"
