from __future__ import annotations

from decimal import Decimal
import os
from pathlib import Path

import polars as pl
import pytest

from ctr_loader.assumption_loader import get_assumptions
from ctr_loader.basis_loader import get_basis
from ctr_loader.ctr_loader_v2 import load_ctr
from pricing_engine.engine import (
    build_context,
    price_all_products,
)
from pricing_engine.persistence.mapper import (
    map_category_configs,
    map_ext_fc_results,
    map_member_result,
    map_product_config,
    resolve_member_source_role,
)
from pricing_engine.persistence.results import (
    money,
)


pytestmark = pytest.mark.integration


MEMBER_PRODUCTS = (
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
    "gip",
    "tip",
    "educate_a_child",
)


def _required_real_ctr():
    value = os.getenv("GAP_REAL_CTR_PATH")

    if not value:
        pytest.skip(
            "Set GAP_REAL_CTR_PATH to run the real CTR gate."
        )

    path = Path(value)

    if not path.exists():
        pytest.fail(
            f"GAP_REAL_CTR_PATH does not exist: {path}"
        )

    return path


def _backend_root():
    return Path(__file__).resolve().parents[3] / "BackendEngine"


def _quantized_sum(frame, column):
    if column not in frame.columns:
        return Decimal("0")

    total = Decimal("0")

    for value in frame[column].to_list():
        if value is None:
            continue

        # Persistence rounds each row before SQL, therefore the
        # reconciliation must sum individually persisted values.
        total += money(
            value,
            column,
        )

    return total


def test_real_ctr_maps_complete_engine_contract():
    ctr_path = _required_real_ctr()

    backend = _backend_root()

    basis_path = (
        backend
        / "basis_snapshots"
        / "basis_v2026_08"
    )

    assumption_path = (
        backend
        / "assumption_snapshots"
        / "assumption_A2026_08"
    )

    assert basis_path.exists()
    assert assumption_path.exists()

    basis = get_basis(basis_path)
    assumptions = get_assumptions(
        assumption_path
    )

    ctr = load_ctr(ctr_path)

    assert ctr.scheme.scheme_name == "Fictitious Test All"
    assert ctr.scheme.quote_number == 1

    ctx = build_context(
        ctr,
        assumptions,
    )

    results = price_all_products(
        ctr,
        basis,
        assumptions,
        ctx,
    )

    assert tuple(results) == ctr.active_products

    assert len(results) == 14

    # ------------------------------------------------------------
    # Product/category configuration contract
    # ------------------------------------------------------------

    product_configs = {
        product: map_product_config(
            ctr,
            product,
        )
        for product in ctr.active_products
    }

    assert len(product_configs) == 14

    category_configs = {
        product: map_category_configs(
            ctr,
            product,
        )
        for product in ctr.active_products
    }

    assert all(
        len(category_configs[product]) == 6
        for product in ctr.active_products
    )

    assert sum(
        len(items)
        for items in category_configs.values()
    ) == 84

    # ------------------------------------------------------------
    # Member-source populations
    # ------------------------------------------------------------

    expected_roles = {
        "gla_sheet",
        "sp_sheet",
        "fc_sheet",
        "gip_sheet",
        "tip_sheet",
    }

    actual_roles = {
        resolve_member_source_role(
            product,
            ctr,
        )
        for product in MEMBER_PRODUCTS
    }

    assert actual_roles == expected_roles

    for role in expected_roles:
        assert ctr.members[role].height == 10_000

    # One run-member population per source role/member number.
    expected_run_members = sum(
        ctr.members[role].height
        for role in expected_roles
    )

    assert expected_run_members == 50_000

    # ------------------------------------------------------------
    # Member pricing-result grain
    # ------------------------------------------------------------

    member_result_rows = sum(
        results[product].height
        for product in MEMBER_PRODUCTS
    )

    assert member_result_rows == 130_000

    for product in MEMBER_PRODUCTS:
        frame = results[product]

        assert frame.height == 10_000
        assert frame["member_no"].min() == 1
        assert frame["member_no"].max() == 10_000

        categories = set(
            frame[
                "category_number"
            ]
            .drop_nulls()
            .unique()
            .to_list()
        )

        assert categories == {
            1, 2, 3, 4, 5, 6
        }

    # ------------------------------------------------------------
    # Prove real rows construct our persistence DTO contract.
    # Use first/middle/last member from every product.
    # ------------------------------------------------------------

    fake_run_quote = (
        "00000000-0000-0000-0000-000000000001"
    )

    fake_product = (
        "00000000-0000-0000-0000-000000000002"
    )

    fake_category = (
        "00000000-0000-0000-0000-000000000003"
    )

    sampled_dtos = []

    for product in MEMBER_PRODUCTS:
        frame = results[product]

        for index in (
            0,
            frame.height // 2,
            frame.height - 1,
        ):
            row = frame.row(
                index,
                named=True,
            )

            dto = map_member_result(
                row,
                run_quote_id=fake_run_quote,
                run_member_id=index + 1,
                quote_product_id=fake_product,
                category_config_id=fake_category,
            )

            sampled_dtos.append(dto)

    assert len(sampled_dtos) == 39

    # ------------------------------------------------------------
    # Ext-FC is rate-card grain, not member grain.
    # ------------------------------------------------------------

    ext_frame = results["ext_fc"]

    assert ext_frame.height == 30
    assert "member_no" not in ext_frame.columns

    ext_category_ids = {
        category: (
            "00000000-0000-0000-0000-"
            f"{category:012d}"
        )
        for category in range(1, 7)
    }

    ext_rows = map_ext_fc_results(
        ext_frame,
        run_quote_id=fake_run_quote,
        quote_product_id=fake_product,
        category_config_ids=ext_category_ids,
    )

    assert len(ext_rows) == 30

    # ------------------------------------------------------------
    # Quantized persistence totals.
    #
    # Compare these values to SQL after the bulk writer exists.
    # ------------------------------------------------------------

    quantized_annual = Decimal("0")
    quantized_cover = Decimal("0")

    raw_application_annual = 0.0
    raw_application_cover = 0.0

    product_totals = {}

    for product, frame in results.items():
        active = (
            frame.filter(
                pl.col("product_active")
            )
            if "product_active" in frame.columns
            else frame
        )

        annual_q = _quantized_sum(
            active,
            "total_annual_premium",
        )

        cover_q = _quantized_sum(
            active,
            "total_cover",
        )

        quantized_annual += annual_q
        quantized_cover += cover_q

        raw_annual = (
            float(
                active[
                    "total_annual_premium"
                ].sum()
            )
            if "total_annual_premium"
            in active.columns
            else 0.0
        )

        raw_cover = (
            float(
                active[
                    "total_cover"
                ].sum()
            )
            if "total_cover"
            in active.columns
            else 0.0
        )

        raw_application_annual += raw_annual
        raw_application_cover += raw_cover

        product_totals[product] = {
            "rows": frame.height,
            "active_rows": active.height,
            "annual_quantized": annual_q,
            "cover_quantized": cover_q,
        }

    # Existing unchanged application totals captured from the
    # authoritative real-CTR pricing run.
    assert abs(
        raw_application_annual
        - 124_382_061.03010455
    ) < 0.01

    assert abs(
        raw_application_cover
        - 30_228_943_391.614258
    ) < 0.01

    # Persisted totals will be these row-wise quantized values,
    # not a single rounding of the floating-point grand total.
    assert quantized_annual > 0
    assert quantized_cover > 0

    print(
        "REAL CTR PRE-PERSISTENCE CONTRACT",
        {
            "products": 14,
            "categories": 84,
            "run_members": expected_run_members,
            "member_result_rows": member_result_rows,
            "ext_fc_rows": len(ext_rows),
            "raw_annual": raw_application_annual,
            "quantized_annual": str(
                quantized_annual
            ),
            "raw_cover": raw_application_cover,
            "quantized_cover": str(
                quantized_cover
            ),
        },
    )
