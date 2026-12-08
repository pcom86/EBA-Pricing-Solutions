from __future__ import annotations

import math
from typing import Any

from .golden_pricing_fixtures import golden_ctr, golden_totals


EXPECTED_CATEGORY_PRODUCTS = ("gip", "tip", "fc", "ext_fc")
MEMBER_SHEETS = ("gla_sheet", "sp_sheet", "fc_sheet", "gip_sheet", "tip_sheet")


def test_golden_ctr_member_population_matches_golden_rows(
    golden_ctr,
    golden_totals: dict[str, Any],
) -> None:
    expected_population = int(golden_totals["products"]["gla"]["rows"])

    for sheet in MEMBER_SHEETS:
        assert sheet in golden_ctr.members, f"CTR is missing member sheet {sheet!r}"
        assert golden_ctr.members[sheet].height == expected_population, (
            f"{sheet} member population differs from the golden product rows"
        )


def test_golden_ctr_active_category_sets_and_pricing_inputs(golden_ctr) -> None:
    scheme = golden_ctr.scheme

    for product in EXPECTED_CATEGORY_PRODUCTS:
        category_ids = golden_ctr.active_categories[product]
        assert len(category_ids) == 6, f"{product} active category count differs"

        loaded_categories = set(
            golden_ctr.categories
            .filter(golden_ctr.categories["product"] == product)["category_number"]
            .drop_nulls()
            .to_list()
        )
        assert set(category_ids) == loaded_categories, (
            f"{product} active categories do not match the loaded category table"
        )

    for product, fields in (
        (
            "gip",
            (
                "gip_core_benefit_perc",
                "gip_core_benefit_layer",
                "gip_hcc_benefit_perc",
                "gip_hcc_benefit_layer",
                "gip_waiting_period",
                "gip_escalation_pct",
                "gip_include_conversion_option",
                "gip_include_hcc_waiver",
            ),
        ),
        (
            "tip",
            (
                "tip_core_benefit_perc",
                "tip_core_benefit_layer",
                "tip_hcc_benefit_perc",
                "tip_hcc_benefit_layer",
                "tip_waiting_period",
                "tip_escalation_pct",
                "tip_payment_period",
            ),
        ),
    ):
        active = set(golden_ctr.active_categories[product])
        for field in fields:
            values = getattr(scheme, field)
            assert set(values) == active, f"{field} does not cover active {product} categories"

        for field in (fields[0], fields[1], fields[2], fields[3]):
            assert all(len(vector) == 4 for vector in getattr(scheme, field).values()), (
                f"{field} must contain four benefit layers per category"
            )

    fc_categories = set(golden_ctr.active_categories["fc"])
    assert set(scheme.fc_benefit_amounts) == fc_categories
    assert all(scheme.fc_benefit_amounts[category] for category in fc_categories)

    ext_fc_categories = set(golden_ctr.active_categories["ext_fc"])
    assert set(scheme.ext_fc_age_bands) == ext_fc_categories
    assert set(scheme.ext_fc_extended_family_selected) == ext_fc_categories
    assert set(scheme.ext_fc_parents_selected) == ext_fc_categories
    for category, band_groups in scheme.ext_fc_age_bands.items():
        assert set(band_groups) == {"parents", "extended_family"}
        for bands in band_groups.values():
            assert bands, f"Ext-FC category {category} has an empty rate-card band group"
            for band in bands:
                assert set(band) == {"start_age", "end_age", "cover"}
                assert band["start_age"] <= band["end_age"]
                assert band["cover"] >= 0

    for field in (
        "annual_fee_gip",
        "admin_fee_pct_gip",
        "annual_fee_tip",
        "admin_fee_pct_tip",
        "annual_fee_fc",
        "admin_fee_pct_fc",
    ):
        value = getattr(scheme, field)
        assert isinstance(value, (int, float)) and math.isfinite(float(value)), (
            f"{field} must load as a finite numeric scheme field"
        )
        assert value >= 0

    for field in ("pct_comm_applied", "collection_fee_pct"):
        value = getattr(scheme, field)
        assert isinstance(value, (int, float)) and math.isfinite(float(value)), (
            f"{field} must load as a finite commission field"
        )

    for field in (
        "initial_commission",
        "collection_commission",
        "include_vat_commission",
    ):
        assert getattr(scheme, field) in {"Yes", "No"}, (
            f"{field} must load as a yes/no selection"
        )

    prb_loadings = scheme.profit_refund_loading_by_product
    assert {"gip", "tip", "fc"}.issubset(prb_loadings)
    assert all(
        math.isfinite(float(prb_loadings[product]))
        for product in ("gip", "tip", "fc")
    )
