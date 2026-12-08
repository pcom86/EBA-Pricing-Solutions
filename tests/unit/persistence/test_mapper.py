from __future__ import annotations

from dataclasses import replace

import polars as pl
import pytest

from ctr_loader.ctr_schemas import (
    CTRBundle,
    SchemeRecord,
)

from BackendEngine.pricing_engine.persistence.mapper import (
    map_category_configs,
    map_member_result,
    map_product_config,
    map_product_results,
    member_source_row,
    resolve_member_source_role,
)


RUN_QUOTE_ID = (
    "00000000-0000-0000-0000-000000000001"
)
QUOTE_PRODUCT_ID = (
    "00000000-0000-0000-0000-000000000002"
)
CATEGORY_CONFIG_ID = (
    "00000000-0000-0000-0000-000000000003"
)


def _ctr(
    *,
    scheme=None,
    categories=None,
    members=None,
    active_products=("gla",),
    active_categories=None,
):
    return CTRBundle(
        ctr_path="synthetic.xlsx",
        ctr_fingerprint="f" * 64,
        loaded_at="2026-11-18T00:00:00Z",
        scheme=scheme or SchemeRecord(),
        categories=(
            categories
            if categories is not None
            else pl.DataFrame(
                schema={
                    "product": pl.Utf8,
                    "variant": pl.Utf8,
                    "category_number": pl.Int64,
                    "field": pl.Utf8,
                    "value": pl.Utf8,
                }
            )
        ),
        members=members or {},
        active_products=active_products,
        active_categories=(
            active_categories
            or {"gla": (1,)}
        ),
        warnings=[],
    )


def test_product_config_maps_existing_scheme_dictionaries():
    scheme = SchemeRecord(
        rating={"gla": "Yes"},
        pricing_basis={"gla": 1.25},
        fees_priced={"gla": 0.05},
        basic_fees={"gla": 0.01},
        rate_basis_by_product={"gla": 1000},
        express_over_gla={"gla": False},
        category_split={"gla": "Yes"},
        scheme_codes={"gla": "ABC"},
    )

    mapped = map_product_config(
        _ctr(scheme=scheme),
        "gla",
    )

    assert mapped.product_key == "gla"
    assert mapped.variant == "default"
    assert (
        mapped.config_json
        ==
        '{"basic_fees":0.01,'
        '"category_split":"Yes",'
        '"express_over_gla":false,'
        '"fees_priced":0.05,'
        '"pricing_basis":1.25,'
        '"rate_basis_by_product":1000,'
        '"rating":"Yes",'
        '"scheme_codes":"ABC"}'
    )
    assert len(mapped.config_hash) == 64


def test_category_mapper_merges_long_form_and_scheme_fields():
    categories = pl.DataFrame(
        [
            {
                "product": "gla",
                "variant": "default",
                "category_number": 1,
                "field": "category_name",
                "value": "Main Members",
            },
            {
                "product": "gla",
                "variant": "default",
                "category_number": 1,
                "field": "category_flag",
                "value": "1001",
            },
            {
                "product": "gla",
                "variant": "default",
                "category_number": 1,
                "field": "benefit_multiple",
                "value": "3",
            },
        ]
    )

    scheme = SchemeRecord(
        max_cover_per_category={
            "gla": {
                1: 5_000_000.0,
            },
        },
    )

    mapped = map_category_configs(
        _ctr(
            scheme=scheme,
            categories=categories,
        ),
        "gla",
    )

    assert len(mapped) == 1

    item = mapped[0]

    assert item.category_number == 1
    assert item.category_name == "Main Members"
    assert item.category_flag == "1001"
    assert item.config_json == (
        '{"benefit_multiple":"3",'
        '"maximum_cover_amount":5000000.0}'
    )


def test_educate_a_child_maps_education_category_fields():
    categories = pl.DataFrame(
        [
            {
                "product": "educate_a_child",
                "variant": "default",
                "category_number": category_number,
                "field": "category_name",
                "value": f"Category {category_number}",
            }
            for category_number in range(1, 7)
        ]
    )

    scheme = SchemeRecord(
        rating={
            "educate_a_child": "Yes",
        },
        education_active={
            category_number: True
            for category_number in range(1, 7)
        },
        education_max_cover={
            category_number: float(
                category_number * 1_000_000
            )
            for category_number in range(1, 7)
        },
        education_multiple={
            category_number: float(
                category_number
            )
            for category_number in range(1, 7)
        },
        education_include_ctc={
            category_number: "Yes"
            for category_number in range(1, 7)
        },
    )

    ctr = _ctr(
        scheme=scheme,
        categories=categories,
        active_products=(
            "educate_a_child",
        ),
        active_categories={
            "educate_a_child": (
                1, 2, 3, 4, 5, 6,
            ),
        },
    )

    mapped = map_category_configs(
        ctr,
        "educate_a_child",
    )

    assert len(mapped) == 6

    assert [
        item.category_number
        for item in mapped
    ] == [1, 2, 3, 4, 5, 6]

    first = mapped[0]

    assert first.category_name == "Category 1"

    payload = __import__("json").loads(
        first.config_json
    )

    # All education_* SchemeRecord fields must be visible to
    # BOTH education products, not only education_guardian.
    assert payload["active"] is True
    assert payload["max_cover"] == 1_000_000.0
    assert payload["multiple"] == 1.0
    assert payload["include_ctc"] == "Yes"


def test_education_guardian_still_maps_education_category_fields():
    categories = pl.DataFrame(
        [
            {
                "product": "education_guardian",
                "variant": "default",
                "category_number": 1,
                "field": "category_name",
                "value": "Guardian",
            }
        ]
    )

    scheme = SchemeRecord(
        rating={
            "education_guardian": "Yes",
        },
        education_active={
            1: True,
        },
        education_max_cover={
            1: 2_000_000.0,
        },
    )

    ctr = _ctr(
        scheme=scheme,
        categories=categories,
        active_products=(
            "education_guardian",
        ),
        active_categories={
            "education_guardian": (1,),
        },
    )

    mapped = map_category_configs(
        ctr,
        "education_guardian",
    )

    assert len(mapped) == 1

    payload = __import__("json").loads(
        mapped[0].config_json
    )

    assert payload["active"] is True
    assert payload["max_cover"] == 2_000_000.0



def test_spouse_source_uses_gla_when_sp_sheet_disabled():
    ctr = _ctr(
        scheme=SchemeRecord(
            spouse_use_sp_sheet=False,
        ),
        active_products=("spouse_gla",),
        active_categories={
            "spouse_gla": (1,),
        },
    )

    assert resolve_member_source_role(
        "spouse_gla",
        ctr,
    ) == "gla_sheet"


def test_spouse_source_uses_sp_sheet_when_enabled():
    ctr = _ctr(
        scheme=SchemeRecord(
            spouse_use_sp_sheet=True,
        ),
        active_products=("spouse_gla",),
        active_categories={
            "spouse_gla": (1,),
        },
    )

    assert resolve_member_source_role(
        "spouse_gla",
        ctr,
    ) == "sp_sheet"


def test_member_source_row_uses_one_based_member_no():
    ctr = _ctr(
        members={
            "gla_sheet": pl.DataFrame(
                {
                    "member_name": [
                        "First",
                        "Second",
                    ],
                    "annual_salary": [
                        100,
                        200,
                    ],
                }
            )
        },
    )

    row = member_source_row(
        ctr,
        "gla",
        2,
    )

    assert row["member_name"] == "Second"
    assert row["annual_salary"] == 200


def test_member_result_mapping_preserves_engine_contract():
    dto = map_member_result(
        {
            "member_no": 1,
            "category_number": 1,
            "rate_basic": 0.123,
            "pre_tax_cover": 1000,
            "total_cover": 1200,
            "basic_technical_premium": 40.55,
            "co_premium": 1.25,
            "waiver_premium": 2,
            "prb_premium": 3,
            "qx": 0.001,
            "profit_margin_amount": 4,
            "total_annual_premium": 50,
            "reporting_incidence": 0.002,
            "status": "active",
            "age": 40,
            "nra_final": 65,
            "product_active": True,
            "co_pct": 0.1,
            "reporting_incidence_x_cover": 2.4,
        },
        run_quote_id=RUN_QUOTE_ID,
        run_member_id=10,
        quote_product_id=QUOTE_PRODUCT_ID,
        category_config_id=CATEGORY_CONFIG_ID,
    )

    assert dto.technical_premium == 40.55
    assert dto.rate_basic == 0.123
    assert dto.category_config_id == (
        CATEGORY_CONFIG_ID
    )
    assert dto.result_json == (
        '{"age":40,'
        '"co_pct":0.1,'
        '"nra_final":65,'
        '"product_active":true,'
        '"reporting_incidence_x_cover":2.4,'
        '"status":"active"}'
    )


def test_product_results_map_members_and_categories():
    frame = pl.DataFrame(
        {
            "member_no": [1, 2],
            "category_number": [1, 2],
            "basic_technical_premium": [
                10.0,
                20.0,
            ],
            "total_cover": [
                1000.0,
                2000.0,
            ],
        }
    )

    results = map_product_results(
        frame,
        run_quote_id=RUN_QUOTE_ID,
        quote_product_id=QUOTE_PRODUCT_ID,
        run_member_ids={
            1: 101,
            2: 102,
        },
        category_config_ids={
            1: CATEGORY_CONFIG_ID,
            2: (
                "00000000-0000-0000-0000-000000000004"
            ),
        },
    )

    assert len(results) == 2
    assert results[0].run_member_id == 101
    assert results[0].technical_premium == 10.0
    assert results[1].run_member_id == 102
    assert results[1].technical_premium == 20.0


def test_product_results_reject_missing_member_mapping():
    frame = pl.DataFrame(
        {
            "member_no": [2],
            "category_number": [1],
        }
    )

    with pytest.raises(KeyError):
        map_product_results(
            frame,
            run_quote_id=RUN_QUOTE_ID,
            quote_product_id=QUOTE_PRODUCT_ID,
            run_member_ids={
                1: 101,
            },
            category_config_ids={
                1: CATEGORY_CONFIG_ID,
            },
        )


def test_mapper_does_not_mutate_input_frame():
    frame = pl.DataFrame(
        {
            "member_no": [1],
            "category_number": [1],
            "basic_technical_premium": [10.0],
        }
    )

    before = frame.clone()

    map_product_results(
        frame,
        run_quote_id=RUN_QUOTE_ID,
        quote_product_id=QUOTE_PRODUCT_ID,
        run_member_ids={
            1: 101,
        },
        category_config_ids={
            1: CATEGORY_CONFIG_ID,
        },
    )

    assert frame.equals(before)
