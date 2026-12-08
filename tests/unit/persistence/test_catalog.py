from __future__ import annotations

from BackendEngine.ctr_loader.products_registry import (
    PRODUCT_REGISTRY,
)
from BackendEngine.pricing_engine.persistence.catalog import (
    PRODUCT_CATALOG,
    PRODUCT_VARIANTS,
)


def test_catalog_exactly_matches_product_registry_keys():
    assert [
        entry.engine_product_code
        for entry in PRODUCT_CATALOG
    ] == list(PRODUCT_REGISTRY)


def test_catalog_display_names_match_product_registry():
    for entry in PRODUCT_CATALOG:
        assert (
            entry.display_name
            == PRODUCT_REGISTRY[
                entry.engine_product_code
            ].display_name
        )


def test_catalog_sort_order_is_registry_order():
    assert [
        entry.sort_order
        for entry in PRODUCT_CATALOG
    ] == list(range(1, 16))


def test_catalog_codes_are_stable_engine_keys():
    assert all(
        entry.code
        == entry.engine_product_code
        for entry in PRODUCT_CATALOG
    )


def test_required_variant_codes_are_present():
    assert PRODUCT_VARIANTS == (
        ("default", "Default"),
        ("standalone", "Standalone"),
    )
