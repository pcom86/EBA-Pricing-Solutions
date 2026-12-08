from __future__ import annotations

import os
from pathlib import Path
import sys
import uuid

import pyodbc
import pytest


REPO_ROOT = Path(__file__).resolve().parents[3]
BACKEND_ROOT = REPO_ROOT / "BackendEngine"

if str(BACKEND_ROOT) not in sys.path:
    sys.path.insert(0, str(BACKEND_ROOT))

from ctr_loader.ctr_loader_v2 import load_ctr
from pricing_engine.persistence.integration import (
    PricingQuoteIdentity,
    establish_quote_parent_graph,
    establish_quote_product_graph,
)
from pricing_engine.persistence.mapper import (
    map_category_configs,
    resolve_product_variant,
)


pytestmark = pytest.mark.integration


def _connection_string() -> str:
    server = os.environ["GAP_SQL_SERVER"]
    database = os.environ["GAP_SQL_DATABASE"]
    trust = os.environ.get(
        "GAP_SQL_TRUST_SERVER_CERTIFICATE",
        "1",
    )

    return (
        "DRIVER={ODBC Driver 18 for SQL Server};"
        f"SERVER={server};"
        f"DATABASE={database};"
        "Trusted_Connection=yes;"
        "Encrypt=yes;"
        f"TrustServerCertificate={'yes' if trust == '1' else 'no'};"
    )


def test_real_ctr_establishes_production_quote_product_graph():
    ctr_path = os.environ.get("GAP_REAL_CTR_PATH")

    if not ctr_path:
        pytest.skip("GAP_REAL_CTR_PATH is not configured")

    path = Path(ctr_path)

    if not path.is_file():
        pytest.skip(
            f"Real CTR does not exist: {path}"
        )

    ctr = load_ctr(path)

    assert len(ctr.active_products) == 14

    mapped_category_total = sum(
        len(map_category_configs(ctr, product_key))
        for product_key in ctr.active_products
    )

    assert mapped_category_total == 84

    variants = {
        product_key: resolve_product_variant(
            product_key,
            ctr,
        )
        for product_key in ctr.active_products
    }

    assert sum(
        variant == "default"
        for variant in variants.values()
    ) == 12

    assert sum(
        variant == "standalone"
        for variant in variants.values()
    ) == 2

    assert variants["lsdb"] == "standalone"
    assert variants["ci"] == "standalone"

    connection_string = _connection_string()
    suffix = uuid.uuid4().hex[:12]

    connection = pyodbc.connect(
        connection_string,
        autocommit=False,
    )
    cursor = connection.cursor()

    case_id = None
    scheme_id = None
    quote_id = None
    quote_version_id = None

    try:
        identity = PricingQuoteIdentity(
            scheme_business_key=(
                f"STAGE2B-SCHEME-{suffix}"
            ),
            scheme_name=(
                "Stage 2B Real CTR Integration"
            ),
            quote_sequence=1,
            quote_type_code=(
                ctr.scheme.quote_type
            ),
            quote_group_code=(
                ctr.scheme.quote_group
            ),
            tender_number=(
                f"STAGE2B-{suffix}"
            ),
            external_quote_number=(
                f"STAGE2B-{suffix}"
            ),
        )

        parent = establish_quote_parent_graph(
            connection_string,
            identity=identity,
            calculation_date=(
                ctr.scheme.calculation_date
            ),
            commencement_date=(
                ctr.scheme.commencement_date
            ),
        )

        case_id = parent.case_id
        scheme_id = parent.scheme_id
        quote_id = parent.quote_id
        quote_version_id = (
            parent.quote_version_id
        )

        graph = establish_quote_product_graph(
            connection_string,
            ctr=ctr,
            quote_version_id=quote_version_id,
        )

        assert graph.quote_version_id == (
            quote_version_id
        )
        assert len(
            graph.quote_product_ids
        ) == 14
        assert sum(
            len(categories)
            for categories
            in graph.category_config_ids.values()
        ) == 84
        assert len(
            graph.scheme_category_ids
        ) == 6

        persisted = cursor.execute(
            """
            SELECT
                (
                    SELECT COUNT(*)
                    FROM pricing.quote_product
                    WHERE quote_version_id = ?
                ) AS quote_products,
                (
                    SELECT COUNT(*)
                    FROM pricing.scheme_category
                    WHERE quote_version_id = ?
                ) AS scheme_categories,
                (
                    SELECT COUNT(*)
                    FROM pricing.category_config cc
                    JOIN pricing.quote_product qp
                      ON qp.quote_product_id =
                         cc.quote_product_id
                    WHERE qp.quote_version_id = ?
                ) AS category_configs
            """,
            quote_version_id,
            quote_version_id,
            quote_version_id,
        ).fetchone()

        assert persisted.quote_products == 14
        assert persisted.scheme_categories == 6
        assert persisted.category_configs == 84

        persisted_variants = cursor.execute(
            """
            SELECT
                p.engine_product_code,
                pv.code AS variant_code
            FROM pricing.quote_product qp
            JOIN pricing.product p
              ON p.product_id = qp.product_id
            JOIN pricing.product_variant pv
              ON pv.product_variant_id =
                 qp.product_variant_id
            WHERE qp.quote_version_id = ?
            ORDER BY p.sort_order
            """,
            quote_version_id,
        ).fetchall()

        variant_by_product = {
            row.engine_product_code:
                row.variant_code
            for row in persisted_variants
        }

        assert variant_by_product == variants

        print(
            "STAGE 2A REAL CTR QUOTE GRAPH",
            {
                "case_id": parent.case_id,
                "scheme_id": parent.scheme_id,
                "quote_id": parent.quote_id,
                "quote_version_id": (
                    parent.quote_version_id
                ),
                "quote_version_hash": (
                    parent.config_hash
                ),
                "quote_products": (
                    persisted.quote_products
                ),
                "scheme_categories": (
                    persisted.scheme_categories
                ),
                "category_configs": (
                    persisted.category_configs
                ),
                "variants": {
                    "default": 12,
                    "standalone": 2,
                },
            },
        )

    finally:
        # Delete only this test's graph, from leaves to roots.
        cleanup = pyodbc.connect(
            connection_string,
            autocommit=False,
        )
        cleanup_cursor = cleanup.cursor()

        try:
            if quote_version_id is not None:
                cleanup_cursor.execute(
                    """
                    DELETE cc
                    FROM pricing.category_config cc
                    JOIN pricing.quote_product qp
                      ON qp.quote_product_id =
                         cc.quote_product_id
                    WHERE qp.quote_version_id = ?
                    """,
                    quote_version_id,
                )

                cleanup_cursor.execute(
                    """
                    DELETE FROM pricing.quote_product
                    WHERE quote_version_id = ?
                    """,
                    quote_version_id,
                )

                cleanup_cursor.execute(
                    """
                    DELETE FROM pricing.scheme_category
                    WHERE quote_version_id = ?
                    """,
                    quote_version_id,
                )

                cleanup_cursor.execute(
                    """
                    DELETE FROM pricing.quote_version
                    WHERE quote_version_id = ?
                    """,
                    quote_version_id,
                )

            if quote_id is not None:
                cleanup_cursor.execute(
                    """
                    DELETE FROM pricing.quote
                    WHERE quote_id = ?
                    """,
                    quote_id,
                )

            if scheme_id is not None:
                cleanup_cursor.execute(
                    """
                    DELETE FROM pricing.scheme
                    WHERE scheme_id = ?
                    """,
                    scheme_id,
                )

            if case_id is not None:
                cleanup_cursor.execute(
                    """
                    DELETE FROM pricing.case_
                    WHERE case_id = ?
                    """,
                    case_id,
                )

            cleanup.commit()
        except Exception:
            cleanup.rollback()
            raise
        finally:
            cleanup.close()
            connection.close()
