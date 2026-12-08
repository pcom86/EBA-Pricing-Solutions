from __future__ import annotations

import uuid

import pytest

from BackendEngine.pricing_engine.persistence.catalog import (
    PRODUCT_CATALOG,
    resolve_product_id,
    resolve_product_ids,
    resolve_product_variant_id,
    seed_product_catalog,
)


pytestmark = pytest.mark.integration


def test_seed_product_catalog_is_idempotent(
    cur,
):
    first = seed_product_catalog(
        cur
    )

    second = seed_product_catalog(
        cur
    )

    assert first == second

    assert set(first) == {
        item.engine_product_code
        for item in PRODUCT_CATALOG
    }

    assert len(first) == 15

    count = cur.execute(
        """
        SELECT COUNT(*)
        FROM pricing.product p
        JOIN pricing.product_family pf
            ON pf.product_family_id =
               p.product_family_id
        WHERE pf.code = 'GAP'
        """
    ).fetchval()

    assert count == 15

    variant_count = cur.execute(
        """
        SELECT COUNT(*)
        FROM pricing.product_variant
        WHERE code IN (
            'default',
            'standalone'
        )
        """
    ).fetchval()

    assert variant_count == 2


def test_product_resolvers_use_stable_reference_keys(
    cur,
):
    seeded = seed_product_catalog(
        cur
    )

    assert resolve_product_id(
        cur,
        "gla",
    ) == seeded["gla"]

    subset = resolve_product_ids(
        cur,
        [
            "gla",
            "gip",
            "gla",
            "ext_fc",
        ],
    )

    assert set(subset) == {
        "gla",
        "gip",
        "ext_fc",
    }

    assert (
        resolve_product_variant_id(
            cur,
            "default",
        )
        > 0
    )

    assert (
        resolve_product_variant_id(
            cur,
            "standalone",
        )
        > 0
    )


def test_product_resolver_rejects_unknown_key(
    cur,
):
    seed_product_catalog(cur)

    with pytest.raises(KeyError):
        resolve_product_id(
            cur,
            "does_not_exist",
        )


def test_product_resolver_rejects_ambiguous_engine_key(
    cur,
):
    seed_product_catalog(cur)

    family_id = cur.execute(
        """
        SELECT product_family_id
        FROM pricing.product_family
        WHERE code = 'GAP'
        """
    ).fetchval()

    fake_code = (
        "AMB-"
        + uuid.uuid4().hex[:12]
    )

    cur.execute(
        """
        INSERT INTO pricing.product (
            code,
            display_name,
            product_family_id,
            engine_product_code,
            sort_order,
            is_active
        )
        VALUES (?, 'Ambiguous GLA', ?, 'gla', 999, 1)
        """,
        fake_code,
        family_id,
    )

    with pytest.raises(
        ValueError,
        match="Multiple active products",
    ):
        resolve_product_id(
            cur,
            "gla",
        )
