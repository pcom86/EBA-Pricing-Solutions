from __future__ import annotations

import os
import uuid

import pyodbc
import pytest

from BackendEngine.pricing_engine.persistence.members import (
    RunMemberRecord,
)
from BackendEngine.pricing_engine.persistence.objects import (
    StoredObject,
)
from BackendEngine.pricing_engine.persistence.runs import (
    RunVersions,
)
from BackendEngine.pricing_engine.persistence.service import (
    PendingInputObject,
    PendingRunMember,
    PricingExecutionRequest,
    persist_pricing_execution,
)

pytestmark = pytest.mark.integration


def _connection_string():
    configured = os.getenv(
        "GAP_PRICING_TEST_DB_CONNECTION_STRING"
    )

    if configured:
        return configured

    server = os.getenv(
        "GAP_PRICING_TEST_DB_SERVER",
        r"localhost\SQLEXPRESS",
    )
    database = os.getenv(
        "GAP_PRICING_TEST_DB_NAME",
        "GapPricingSchemaTest_Mohamed",
    )
    driver = os.getenv(
        "GAP_PRICING_TEST_DB_DRIVER",
        "ODBC Driver 18 for SQL Server",
    )

    return (
        f"DRIVER={{{driver}}};"
        f"SERVER={server};"
        f"DATABASE={database};"
        "Trusted_Connection=yes;"
        "Encrypt=no;"
        "TrustServerCertificate=yes;"
    )


def test_service_resolves_generated_object_id_for_bulk_members(
    db,
    seeded,
):
    # Version/quote prerequisites belong to the fixture connection.
    db.commit()

    local_key = "gla_sheet"
    correlation_id = str(uuid.uuid4())

    request = PricingExecutionRequest(
        versions=RunVersions(
            engine_version_id=seeded[
                "engine_version"
            ],
            basis_version_id=seeded[
                "basis_version"
            ],
            assumption_version_id=seeded[
                "assumption_version"
            ],
        ),
        quote_version_id=seeded["quote_version"],
        batch_slot=1,
        correlation_id=correlation_id,
        pending_input_objects=(
            PendingInputObject(
                local_object_key=local_key,
                record=StoredObject(
                    bucket="gap-pricing-test",
                    object_key=(
                        f"local-object/{uuid.uuid4()}"
                    ),
                    version_id="v1",
                    zone="INPUT",
                    object_type_code="MEMBER_SOURCE",
                    content_type="application/json",
                    size_bytes=100,
                    sha256="d" * 64,
                ),
            ),
        ),
        run_members=tuple(
            PendingRunMember(
                local_member_key=f"gla:{index}",
                local_object_key=local_key,
                # Placeholder object ID is intentionally not the
                # persisted value; service replaces it transactionally.
                record=RunMemberRecord(
                    run_quote_id=seeded["run"],
                    source_object_id=seeded[
                        "source_object"
                    ],
                    source_row_index=index,
                    raw_member_json=(
                        '{"annual_salary":100000}'
                    ),
                ),
            )
            for index in range(1, 6)
        ),
    )

    result = persist_pricing_execution(
        _connection_string(),
        request,
    )

    verify = pyodbc.connect(
        _connection_string(),
        autocommit=True,
    )

    try:
        cur = verify.cursor()

        assert len(
            result.stored_object_ids
        ) == 1

        generated_object_id = (
            result.stored_object_ids[0]
        )

        rows = cur.execute(
            """
            SELECT
                source_object_id,
                source_row_index
            FROM pricing.run_member
            WHERE run_quote_id = ?
            ORDER BY source_row_index
            """,
            result.run_quote_id,
        ).fetchall()

        assert len(rows) == 5

        assert all(
            str(row.source_object_id).lower()
            == generated_object_id.lower()
            for row in rows
        )

        assert [
            row.source_row_index
            for row in rows
        ] == [1, 2, 3, 4, 5]

    finally:
        cur = verify.cursor()

        cur.execute(
            """
            DELETE FROM pricing.run_status_event
            WHERE run_id = ?
            """,
            result.run_id,
        )
        cur.execute(
            """
            DELETE FROM pricing.run_member
            WHERE run_quote_id = ?
            """,
            result.run_quote_id,
        )
        cur.execute(
            """
            DELETE FROM pricing.run_quote
            WHERE run_id = ?
            """,
            result.run_id,
        )
        cur.execute(
            """
            DELETE FROM pricing.run
            WHERE run_id = ?
            """,
            result.run_id,
        )
        cur.execute(
            """
            DELETE FROM pricing.stored_object
            WHERE object_id = ?
            """,
            result.stored_object_ids[0],
        )

        verify.close()
