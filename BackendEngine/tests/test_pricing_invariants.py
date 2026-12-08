from __future__ import annotations

import math
from dataclasses import replace

import polars as pl
import pytest

from pricing_engine import engine
from pricing_engine.engine import build_context

from .golden_pricing_fixtures import (
    golden_ctr,
    golden_priced_result,
    golden_totals,
    pricing_bundles,
)


TOTAL_COMPONENTS = (
    "basic_technical_premium",
    "aids_technical_premium",
    "co_premium",
    "waiver_premium",
    "prb_premium",
    "ctc_premium",
    "reinstatement_premium",
)


def _finite_column(frame: pl.DataFrame, column: str) -> bool:
    values = frame[column].cast(pl.Float64, strict=False).drop_nulls().to_list()
    return all(math.isfinite(float(value)) for value in values)


def _close(actual: float, expected: float) -> bool:
    return math.isclose(actual, expected, rel_tol=1e-11, abs_tol=1e-8)


@pytest.mark.parametrize("product", ("gip", "tip"))
def test_gip_tip_total_reconciles_to_engine_components(
    product: str,
    golden_priced_result,
) -> None:
    frame = golden_priced_result.per_product_results[product]
    # These are the total's engine components; GIP/TIP skip PRB calculation,
    # and fees, commission, and outsource charges are outside member premium.
    component_total = frame.select(
        pl.sum_horizontal([pl.col(column) for column in TOTAL_COMPONENTS])
        .alias("component_total")
    )["component_total"]

    mismatches = [
        (index, float(actual), float(expected))
        for index, (actual, expected) in enumerate(
            zip(frame["total_annual_premium"], component_total, strict=True)
        )
        if not _close(float(actual), float(expected))
    ]
    assert not mismatches, (
        f"{product} total_annual_premium does not reconcile to engine components; "
        f"first mismatch={mismatches[0] if mismatches else None}"
    )
    assert frame["prb_premium"].sum() == 0.0, (
        f"{product} skips PRB premium under its pricing recipe"
    )


def test_quote_product_counts_and_aggregate_reconcile(
    golden_priced_result,
    golden_totals,
) -> None:
    annual_premium = 0.0
    for product, frame in golden_priced_result.per_product_results.items():
        # Match quote_runner's fallback for non-member outputs without premiums.
        active = (
            frame.filter(pl.col("product_active"))
            if "product_active" in frame.columns
            else frame
        )
        active_count = active.height
        if "total_annual_premium" in active.columns:
            annual_premium += float(active["total_annual_premium"].sum())

        expected_count = int(golden_totals["products"][product]["active_rows"])
        assert active_count == expected_count, (
            f"{product} active member count differs from the golden product totals"
        )

    assert _close(
        annual_premium,
        float(golden_priced_result.aggregates["total_annual_premium"]),
    ), "quote aggregate includes a different set of active member premiums"


def test_gip_disabled_hcc_waiver_is_zero(
    golden_priced_result,
    pricing_bundles,
) -> None:
    frame = golden_priced_result.per_product_results["gip"]
    ctr = golden_priced_result.ctr_bundle
    scheme = ctr.scheme
    active_categories = set(ctr.active_categories["gip"])
    waiver_selections = scheme.gip_include_hcc_waiver
    assert active_categories.issubset(waiver_selections), (
        "GIP HCC-waiver selection is missing for an active category"
    )
    assert all(
        waiver_selections[category] in {"Yes", "No"}
        for category in active_categories
    ), "GIP HCC-waiver selection is missing or invalid for an active category"

    disabled_categories = [
        category
        for category in sorted(active_categories)
        if waiver_selections[category] == "No"
    ]
    assert disabled_categories, "Certified GIP fixture has no disabled HCC-waiver category"
    disabled = frame.filter(pl.col("category_number").is_in(disabled_categories))
    assert disabled["waiver_premium"].sum() == 0.0, (
        "GIP HCC waiver premium is nonzero while the option is disabled"
    )

    enabled = frame.filter(
        pl.col("product_active")
        & pl.col("category_number").is_in(
            [
                category
                for category in sorted(active_categories)
                if waiver_selections[category] == "Yes"
            ]
        )
    )
    assert enabled.height > 0
    assert enabled["waiver_premium"].sum() > 0.0, (
        "GIP HCC waiver premium is zero for all enabled categories"
    )

    basis, assumptions = pricing_bundles
    enabled_selections = dict(waiver_selections)
    for category in disabled_categories:
        enabled_selections[category] = "Yes"
    enabled_ctr = replace(
        ctr,
        scheme=replace(
            scheme,
            gip_include_hcc_waiver=enabled_selections,
        ),
    )
    enabled_result = engine.price(
        "gip",
        enabled_ctr,
        basis,
        assumptions,
        build_context(enabled_ctr, assumptions),
    )

    verified_disabled_category = False
    for category in disabled_categories:
        active_category = frame.filter(
            pl.col("product_active")
            & (pl.col("category_number") == category)
            & (pl.col("basic_technical_premium") > 0)
        )
        active_category = active_category.sort("member_no")
        if active_category.height == 0:
            continue

        enabled_category = enabled_result.filter(
            pl.col("product_active")
            & (pl.col("category_number") == category)
            & (pl.col("basic_technical_premium") > 0)
        )
        assert set(enabled_category["member_no"].to_list()) == set(
            active_category["member_no"].to_list()
        ), f"Changing the HCC option changed GIP eligibility for {category}"
        if enabled_category["waiver_premium"].sum() > 0.0:
            assert active_category["waiver_premium"].sum() == 0.0, (
                f"GIP HCC waiver is nonzero while disabled for category {category}"
            )
            verified_disabled_category = True
            break

    assert verified_disabled_category, (
        "Could not demonstrate a positively priced GIP category whose positive "
        "HCC waiver is suppressed only while the option is disabled"
    )


def test_zero_escalation_matches_unescalated_technical_premium(
    golden_priced_result,
) -> None:
    for product, selections in (
        ("gip", golden_priced_result.ctr_bundle.scheme.gip_escalation_pct),
        ("tip", golden_priced_result.ctr_bundle.scheme.tip_escalation_pct),
    ):
        frame = golden_priced_result.per_product_results[product]
        enabled_category_differences = []
        for category, percentage in selections.items():
            selected = frame.filter(
                (pl.col("category_number") == category)
                & pl.col("product_active")
            )
            if percentage != 0:
                enabled_category_differences.extend(
                    not _close(float(actual), float(baseline))
                    for actual, baseline in zip(
                        selected["basic_technical_premium"],
                        selected["basic_excl_esc"],
                        strict=True,
                    )
                )
                continue
            for actual, baseline in zip(
                selected["basic_technical_premium"],
                selected["basic_excl_esc"],
                strict=True,
            ):
                assert _close(float(actual), float(baseline)), (
                    f"{product} category {category} has a premium change "
                    "despite zero escalation"
                )
        assert any(enabled_category_differences), (
            f"{product} positive escalation selections do not affect any active row"
        )


def test_pricing_snapshot_contract(
    pricing_bundles,
) -> None:
    basis, assumptions = pricing_bundles

    required_basis = {
        "gip": {
            "mortality",
            "salary_band",
            "industry",
            "wp_loading",
            "annuity_factors",
            "annuity_esc_loading",
            "annuity_nra_interpolation",
            "wp_annuity_mapping",
            "ip_loading",
            "db_loading",
            "gip_hcc_basis",
        },
        "tip": {
            "mortality",
            "salary_band",
            "industry",
            "wp_loading",
            "tip_annuity_factors",
            "tip_payment_period_map",
            "tip_age_interp",
            "tip_esc_loading",
            "tip_wp_ann_map",
            "tip_db_loading",
        },
        "fc": {"fc_rates", "fc_demographics", "fc_family_composition"},
        "ext_fc": {
            "ext_fc_base_rates",
            "ext_fc_salary_factors",
            "ext_fc_basis_params",
            "ext_fc_assumed_age_dist",
        },
    }

    for product, expected_tables in required_basis.items():
        tables = basis.for_product(product)
        missing = expected_tables.difference(tables)
        assert not missing, f"{product} basis tables missing: {sorted(missing)}"
        assert all(tables[table].height > 0 for table in expected_tables), (
            f"{product} basis contains an empty required table"
        )

    required_columns = {
        "gip": {
            "annuity_factors": {
                "age",
                "gender",
                "wp",
                "ip",
                "nra",
                "esc_key",
                "scheme_size",
                "sal_1",
                "sal_2",
                "sal_3",
            },
        },
        "tip": {
            "tip_annuity_factors": {
                "age",
                "gender",
                "wp",
                "ip",
                "esc_key",
                "scheme_size",
                "max_pp",
                "sal_1",
                "sal_2",
                "sal_3",
            },
        },
        "fc": {
            "fc_rates": {"age_from", "basic_rate", "aids_rate"},
        },
        "ext_fc": {
            "ext_fc_base_rates": {
                "relative_type",
                "age",
                "basic_rate",
                "aids_base_rate",
            },
            "ext_fc_salary_factors": {
                "rate_type",
                "gender",
                "salary_band_from",
                "factor",
            },
            "ext_fc_assumed_age_dist": {
                "relative_type",
                "age",
                "assumed_age_dist_weight",
            },
            "ext_fc_basis_params": {"param_name", "param_value"},
        },
    }
    for product, table_columns in required_columns.items():
        tables = basis.for_product(product)
        for table, expected in table_columns.items():
            missing = expected.difference(tables[table].columns)
            assert not missing, (
                f"{product} basis table {table} is missing columns {sorted(missing)}"
            )

    gip_assumptions = assumptions.for_product("gip")
    assert {
        "product_limits",
        "profit_margins",
        "conversion_option",
        "tax_tables",
    }.issubset(gip_assumptions)
    assert assumptions.for_product("tip").keys() >= {
        "product_limits",
        "profit_margins",
        "tax_tables",
    }
    assert "fc_db_loading" in assumptions.for_product("fc")

    gip_limits = gip_assumptions["product_limits"].filter(
        pl.col("product") == "gip"
    )["param_name"].to_list()
    assert {
        "max_co_age",
        "withdrawal_only_pre_nra_cap_years",
    }.issubset(gip_limits)

    for product in ("gip", "tip"):
        margins = assumptions.for_product(product)["profit_margins"].filter(
            (pl.col("product") == "gip")
            & (pl.col("margin_type") == "standard")
        )
        assert margins.height > 0, f"{product} standard profit assumption is missing"
        assert _finite_column(margins, "margin")

    fc_loading = assumptions.for_product("fc")["fc_db_loading"].filter(
        pl.col("product") == "fc"
    )
    assert fc_loading.height > 0
    assert _finite_column(fc_loading, "loading_factor")
