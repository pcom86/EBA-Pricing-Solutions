"""Canonical GAP product catalogue persistence and resolution."""

from __future__ import annotations

from dataclasses import dataclass


GAP_FAMILY_CODE = "GAP"
GAP_FAMILY_NAME = "GAP Pricing"


@dataclass(frozen=True, slots=True)
class ProductCatalogEntry:
    engine_product_code: str
    display_name: str
    sort_order: int

    @property
    def code(self) -> str:
        return self.engine_product_code


PRODUCT_CATALOG = (
    ProductCatalogEntry(
        "gla",
        "Group Life Assurance",
        1,
    ),
    ProductCatalogEntry(
        "lsdb",
        "Lump Sum Disability Benefit",
        2,
    ),
    ProductCatalogEntry(
        "ci",
        "Critical Illness",
        3,
    ),
    ProductCatalogEntry(
        "spouse_gla",
        "Spouse GLA",
        4,
    ),
    ProductCatalogEntry(
        "spouse_lsdb",
        "Spouse LSDB",
        5,
    ),
    ProductCatalogEntry(
        "terminal",
        "Terminal Illness Cover",
        6,
    ),
    ProductCatalogEntry(
        "accident_death",
        "Accidental Death",
        7,
    ),
    ProductCatalogEntry(
        "accident_disability",
        "Accidental Disability",
        8,
    ),
    ProductCatalogEntry(
        "dismemberment",
        "Dismemberment",
        9,
    ),
    ProductCatalogEntry(
        "fc",
        "Family Cover",
        10,
    ),
    ProductCatalogEntry(
        "ext_fc",
        "Extended Family Cover",
        11,
    ),
    ProductCatalogEntry(
        "gip",
        "Group Income Protection",
        12,
    ),
    ProductCatalogEntry(
        "tip",
        "Temporary Income Protection",
        13,
    ),
    ProductCatalogEntry(
        "educate_a_child",
        "Educate a Child",
        14,
    ),
    ProductCatalogEntry(
        "education_guardian",
        "Education Guardian",
        15,
    ),
)


PRODUCT_VARIANTS = (
    (
        "default",
        "Default",
    ),
    (
        "standalone",
        "Standalone",
    ),
)


def seed_product_catalog(
    cursor,
) -> dict[str, int]:
    """Idempotently seed and validate the canonical GAP catalogue."""
    row = cursor.execute(
        """
        SELECT
            product_family_id,
            display_name,
            is_active
        FROM pricing.product_family
        WHERE code = ?
        """,
        GAP_FAMILY_CODE,
    ).fetchone()

    if row is None:
        family_id = cursor.execute(
            """
            INSERT INTO pricing.product_family (
                code,
                display_name,
                is_active
            )
            OUTPUT INSERTED.product_family_id
            VALUES (?, ?, 1)
            """,
            GAP_FAMILY_CODE,
            GAP_FAMILY_NAME,
        ).fetchval()

        family_id = int(family_id)

    else:
        if (
            row.display_name
            != GAP_FAMILY_NAME
        ):
            raise ValueError(
                "Existing GAP product family has "
                "unexpected display_name"
            )

        if not bool(row.is_active):
            raise ValueError(
                "Existing GAP product family is inactive"
            )

        family_id = int(
            row.product_family_id
        )

    resolved = {}

    for entry in PRODUCT_CATALOG:
        existing = cursor.execute(
            """
            SELECT
                product_id,
                display_name,
                product_family_id,
                engine_product_code,
                requires_product_id,
                sort_order,
                is_active
            FROM pricing.product
            WHERE code = ?
            """,
            entry.code,
        ).fetchone()

        if existing is None:
            product_id = cursor.execute(
                """
                INSERT INTO pricing.product (
                    code,
                    display_name,
                    product_family_id,
                    engine_product_code,
                    requires_product_id,
                    sort_order,
                    is_active
                )
                OUTPUT INSERTED.product_id
                VALUES (?, ?, ?, ?, NULL, ?, 1)
                """,
                entry.code,
                entry.display_name,
                family_id,
                entry.engine_product_code,
                entry.sort_order,
            ).fetchval()

            resolved[
                entry.engine_product_code
            ] = int(product_id)

            continue

        mismatches = []

        if (
            existing.display_name
            != entry.display_name
        ):
            mismatches.append(
                "display_name"
            )

        if (
            int(existing.product_family_id)
            != family_id
        ):
            mismatches.append(
                "product_family_id"
            )

        if (
            existing.engine_product_code
            != entry.engine_product_code
        ):
            mismatches.append(
                "engine_product_code"
            )

        if existing.requires_product_id is not None:
            mismatches.append(
                "requires_product_id"
            )

        if (
            int(existing.sort_order)
            != entry.sort_order
        ):
            mismatches.append(
                "sort_order"
            )

        if not bool(existing.is_active):
            mismatches.append(
                "is_active"
            )

        if mismatches:
            raise ValueError(
                f"Existing product {entry.code!r} "
                "does not match canonical catalogue: "
                + ", ".join(mismatches)
            )

        resolved[
            entry.engine_product_code
        ] = int(
            existing.product_id
        )

    for code, display_name in (
        PRODUCT_VARIANTS
    ):
        existing = cursor.execute(
            """
            SELECT
                product_variant_id,
                display_name,
                is_active
            FROM pricing.product_variant
            WHERE code = ?
            """,
            code,
        ).fetchone()

        if existing is None:
            cursor.execute(
                """
                INSERT INTO pricing.product_variant (
                    code,
                    display_name,
                    is_active
                )
                VALUES (?, ?, 1)
                """,
                code,
                display_name,
            )

            continue

        if (
            existing.display_name
            != display_name
            or not bool(existing.is_active)
        ):
            raise ValueError(
                f"Existing product variant {code!r} "
                "does not match canonical catalogue"
            )

    return resolved


def resolve_product_id(
    cursor,
    engine_product_code: str,
) -> int:
    """Resolve one active canonical product from its engine key."""
    if not isinstance(
        engine_product_code,
        str,
    ) or not engine_product_code.strip():
        raise ValueError(
            "engine_product_code must not be empty"
        )

    code = engine_product_code.strip()

    rows = cursor.execute(
        """
        SELECT product_id
        FROM pricing.product
        WHERE engine_product_code = ?
          AND is_active = 1
        """,
        code,
    ).fetchall()

    if not rows:
        raise KeyError(
            "No active product registered for "
            f"engine_product_code={code!r}"
        )

    if len(rows) != 1:
        raise ValueError(
            "Multiple active products registered for "
            f"engine_product_code={code!r}"
        )

    return int(
        rows[0].product_id
    )


def resolve_product_ids(
    cursor,
    product_keys,
) -> dict[str, int]:
    """Resolve a set of engine product keys without creating rows."""
    result = {}

    for key in product_keys:
        if key in result:
            continue

        result[key] = resolve_product_id(
            cursor,
            key,
        )

    return result


def resolve_product_variant_id(
    cursor,
    code: str,
) -> int:
    """Resolve one active product variant by stable code."""
    if not isinstance(code, str) or not code.strip():
        raise ValueError(
            "product variant code must not be empty"
        )

    normalized = code.strip()

    row = cursor.execute(
        """
        SELECT product_variant_id
        FROM pricing.product_variant
        WHERE code = ?
          AND is_active = 1
        """,
        normalized,
    ).fetchone()

    if row is None:
        raise KeyError(
            f"No active product variant registered for {normalized!r}"
        )

    return int(
        row.product_variant_id
    )
