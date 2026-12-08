from __future__ import annotations

import os
from pathlib import Path
import sys
from types import SimpleNamespace
import uuid

import polars as pl
import pyodbc
import pytest


REPO_ROOT = Path(__file__).resolve().parents[3]
BACKEND_ROOT = REPO_ROOT / "BackendEngine"

if str(BACKEND_ROOT) not in sys.path:
    sys.path.insert(0, str(BACKEND_ROOT))

from ctr_loader.ctr_loader_v2 import load_ctr
import pricing_engine.persistence.integration as integration
from pricing_engine.persistence.integration import (
    PricingPersistencePlan,
    PricingQuoteIdentity,
)
from pricing_engine.persistence.objects import (
    StoredObject,
)
from pricing_engine.persistence.runs import (
    RunVersions,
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
        f"TrustServerCertificate="
        f"{'yes' if trust == '1' else 'no'};"
    )


def _count_rows(
    cursor,
    *,
    tender_number,
    scheme_business_key,
    external_quote_number,
):
    row = cursor.execute(
        """
        SELECT
            (
                SELECT COUNT(*)
                FROM pricing.case_
                WHERE tender_number = ?
            ) AS cases,
            (
                SELECT COUNT(*)
                FROM pricing.scheme
                WHERE scheme_business_key = ?
            ) AS schemes,
            (
                SELECT COUNT(*)
                FROM pricing.quote
                WHERE external_quote_number = ?
            ) AS quotes,
            (
                SELECT COUNT(*)
                FROM pricing.quote_version qv
                JOIN pricing.quote q
                  ON q.quote_id = qv.quote_id
                WHERE q.external_quote_number = ?
            ) AS quote_versions,
            (
                SELECT COUNT(*)
                FROM pricing.quote_product qp
                JOIN pricing.quote_version qv
                  ON qv.quote_version_id =
                     qp.quote_version_id
                JOIN pricing.quote q
                  ON q.quote_id = qv.quote_id
                WHERE q.external_quote_number = ?
            ) AS quote_products,
            (
                SELECT COUNT(*)
                FROM pricing.scheme_category sc
                JOIN pricing.quote_version qv
                  ON qv.quote_version_id =
                     sc.quote_version_id
                JOIN pricing.quote q
                  ON q.quote_id = qv.quote_id
                WHERE q.external_quote_number = ?
            ) AS scheme_categories,
            (
                SELECT COUNT(*)
                FROM pricing.category_config cc
                JOIN pricing.quote_product qp
                  ON qp.quote_product_id =
                     cc.quote_product_id
                JOIN pricing.quote_version qv
                  ON qv.quote_version_id =
                     qp.quote_version_id
                JOIN pricing.quote q
                  ON q.quote_id = qv.quote_id
                WHERE q.external_quote_number = ?
            ) AS category_configs
        """,
        tender_number,
        scheme_business_key,
        external_quote_number,
        external_quote_number,
        external_quote_number,
        external_quote_number,
        external_quote_number,
    ).fetchone()

    return {
        "cases": row.cases,
        "schemes": row.schemes,
        "quotes": row.quotes,
        "quote_versions": row.quote_versions,
        "quote_products": row.quote_products,
        "scheme_categories": row.scheme_categories,
        "category_configs": row.category_configs,
    }


def test_atomic_priced_quote_rolls_back_parent_and_product_graph(
    monkeypatch,
):
    ctr_path = os.environ.get("GAP_REAL_CTR_PATH")

    if not ctr_path:
        pytest.skip(
            "GAP_REAL_CTR_PATH is not configured"
        )

    path = Path(ctr_path)

    if not path.is_file():
        pytest.skip(
            f"Real CTR does not exist: {path}"
        )

    ctr = load_ctr(path)
    connection_string = _connection_string()

    suffix = uuid.uuid4().hex[:12]
    tender_number = f"ATOMIC-{suffix}"
    scheme_business_key = (
        f"ATOMIC-SCHEME-{suffix}"
    )
    external_quote_number = (
        f"ATOMIC-QUOTE-{suffix}"
    )

    identity = PricingQuoteIdentity(
        scheme_business_key=(
            scheme_business_key
        ),
        scheme_name=(
            "Atomic Rollback Integration"
        ),
        quote_sequence=1,
        quote_type_code=(
            ctr.scheme.quote_type
        ),
        quote_group_code=(
            ctr.scheme.quote_group
        ),
        tender_number=tender_number,
        external_quote_number=(
            external_quote_number
        ),
    )

    source_objects = {}

    for role, frame in ctr.members.items():
        source_objects[role] = StoredObject(
            bucket="atomic-rollback-test",
            object_key=(
                f"{suffix}/{role}.json"
            ),
            version_id=suffix,
            zone="INPUT",
            object_type_code="MEMBER_SOURCE",
            content_type="application/json",
            size_bytes=max(
                1,
                frame.estimated_size(),
            ),
            sha256=(
                chr(
                    ord("a")
                    + len(source_objects)
                )
                * 64
            ),
            original_name=f"{role}.json",
        )

    plan = PricingPersistencePlan(
        identity=identity,
        versions=RunVersions(
            # The forced failure occurs before these are
            # evaluated by the execution service.
            engine_version_id=(
                "00000000-0000-0000-0000-000000000001"
            ),
            basis_version_id=(
                "00000000-0000-0000-0000-000000000002"
            ),
            assumption_version_id=(
                "00000000-0000-0000-0000-000000000003"
            ),
        ),
        source_objects=source_objects,
        workbench_version=(
            "atomic-rollback-integration"
        ),
    )

    # Product and category graph construction needs result
    # product keys, but the forced execution failure means
    # member-result columns are not consumed.
    all_results = {
        product_key: pl.DataFrame(
            {
                "member_no": [1],
                "category_number": [1],
            }
        )
        for product_key in ctr.active_products
        if product_key != "ext_fc"
    }

    all_results["ext_fc"] = pl.DataFrame(
        {
            "relative_type": ["extended_family"],
            "band_index": [1],
            "start_age": [0],
            "end_age": [120],
            "cover": [1.0],
            "risk_premium_per_life_pm": [1.0],
            "category_number": [1],
        }
    )

    observed = {}

    def force_failure(cursor, request):
        observed["parent_rows"] = (
            cursor.execute(
                """
                SELECT
                    (
                        SELECT COUNT(*)
                        FROM pricing.case_
                        WHERE tender_number = ?
                    ) AS cases,
                    (
                        SELECT COUNT(*)
                        FROM pricing.quote_product qp
                        JOIN pricing.quote_version qv
                          ON qv.quote_version_id =
                             qp.quote_version_id
                        JOIN pricing.quote q
                          ON q.quote_id = qv.quote_id
                        WHERE q.external_quote_number = ?
                    ) AS quote_products,
                    (
                        SELECT COUNT(*)
                        FROM pricing.category_config cc
                        JOIN pricing.quote_product qp
                          ON qp.quote_product_id =
                             cc.quote_product_id
                        JOIN pricing.quote_version qv
                          ON qv.quote_version_id =
                             qp.quote_version_id
                        JOIN pricing.quote q
                          ON q.quote_id = qv.quote_id
                        WHERE q.external_quote_number = ?
                    ) AS category_configs
                """,
                tender_number,
                external_quote_number,
                external_quote_number,
            ).fetchone()
        )

        raise RuntimeError(
            "forced atomic SQL rollback"
        )

    monkeypatch.setattr(
        integration,
        "persist_pricing_execution_cursor",
        force_failure,
    )

    with pytest.raises(
        RuntimeError,
        match="forced atomic SQL rollback",
    ):
        integration.persist_priced_quote(
            connection_string,
            ctr=ctr,
            all_results=all_results,
            plan=plan,
        )

    assert observed["parent_rows"].cases == 1
    assert (
        observed["parent_rows"].quote_products
        == 14
    )
    assert (
        observed["parent_rows"].category_configs
        == 84
    )

    verification = pyodbc.connect(
        connection_string,
        autocommit=True,
    )

    try:
        remaining = _count_rows(
            verification.cursor(),
            tender_number=tender_number,
            scheme_business_key=(
                scheme_business_key
            ),
            external_quote_number=(
                external_quote_number
            ),
        )
    finally:
        verification.close()

    assert remaining == {
        "cases": 0,
        "schemes": 0,
        "quotes": 0,
        "quote_versions": 0,
        "quote_products": 0,
        "scheme_categories": 0,
        "category_configs": 0,
    }

    print(
        "ATOMIC PRICED QUOTE ROLLBACK",
        {
            "inside_transaction": {
                "cases": 1,
                "quote_products": 14,
                "category_configs": 84,
            },
            "after_rollback": remaining,
        },
    )
