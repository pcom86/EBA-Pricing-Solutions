from __future__ import annotations

from decimal import Decimal
import os
import uuid

import pyodbc
import pytest

from BackendEngine.pricing_engine.persistence.ext_fc import (
    ExtFCRateResult,
)
from BackendEngine.pricing_engine.persistence.members import (
    RunMemberRecord,
)
from BackendEngine.pricing_engine.persistence.objects import (
    StoredObject,
)
from BackendEngine.pricing_engine.persistence.results import (
    AggregatePricingResult,
    MemberPricingResult,
)
from BackendEngine.pricing_engine.persistence.runs import (
    RunVersions,
)
from BackendEngine.pricing_engine.persistence.service import (
    PendingMemberResult,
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


def _count(cur, table, column, value):
    return cur.execute(
        f"SELECT COUNT(*) FROM pricing.{table} "
        f"WHERE {column} = ?",
        value,
    ).fetchval()


def test_service_persists_complete_execution_atomically(
    db,
    cur,
    seeded,
):
    quote_product_id = str(uuid.uuid4())

    family_id = cur.execute(
        """
        INSERT INTO pricing.product_family (
            code,
            display_name
        )
        OUTPUT INSERTED.product_family_id
        VALUES (?, 'Service Family')
        """,
        f"F-{uuid.uuid4().hex[:20]}",
    ).fetchval()

    product_id = cur.execute(
        """
        INSERT INTO pricing.product (
            code,
            display_name,
            product_family_id,
            engine_product_code
        )
        OUTPUT INSERTED.product_id
        VALUES (?, 'Service Product', ?, ?)
        """,
        f"P-{uuid.uuid4().hex[:20]}",
        family_id,
        f"E-{uuid.uuid4().hex[:32]}",
    ).fetchval()

    cur.execute(
        """
        INSERT INTO pricing.quote_product (
            quote_product_id,
            quote_version_id,
            product_id,
            config_json,
            config_schema_version,
            config_hash
        )
        VALUES (?, ?, ?, '{}', '1.0', ?)
        """,
        quote_product_id,
        seeded["quote_version"],
        product_id,
        "a" * 64,
    )

    member_id = str(uuid.uuid4())

    cur.execute(
        """
        INSERT INTO pricing.member_identity (
            member_id,
            scheme_id,
            employee_number
        )
        VALUES (?, ?, ?)
        """,
        member_id,
        seeded["scheme"],
        f"EMP-{uuid.uuid4().hex[:12]}",
    )

    db.commit()

    input_object = StoredObject(
        bucket="gap-pricing-test",
        object_key=(
            f"service/{uuid.uuid4()}/input.json"
        ),
        version_id="v1",
        zone="INPUT",
        object_type_code="JSON",
        content_type="application/json",
        size_bytes=100,
        sha256="b" * 64,
        original_name="input.json",
        created_by=seeded["staff"],
    )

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
        input_objects=(input_object,),
        run_members=(
            PendingRunMember(
                local_member_key="member-1",
                record=RunMemberRecord(
                    run_quote_id=seeded["run"],
                    member_id=member_id,
                    source_object_id=seeded[
                        "source_object"
                    ],
                    source_row_index=1,
                    raw_member_json=(
                        '{"annual_salary":100000.0}'
                    ),
                    match_method_code="EXACT_EMPLOYEE",
                    match_confidence=1.0,
                ),
            ),
        ),
        member_results=(
            PendingMemberResult(
                local_member_key="member-1",
                record=MemberPricingResult(
                    run_quote_id=seeded["run"],
                    run_member_id=1,
                    quote_product_id=quote_product_id,
                    technical_premium="123.45675",
                    total_cover="1000000.00",
                    result_json=(
                        '{"status":"priced"}'
                    ),
                ),
            ),
        ),
        aggregate_results=(
            AggregatePricingResult(
                run_quote_id=seeded["run"],
                quote_product_id=quote_product_id,
                quote_context_code="TECHNICAL",
                number_of_members=1,
                gross_premium="123.45675",
                total_cover="1000000.00",
                config_hash="a" * 64,
            ),
        ),
        requested_by=seeded["staff"],
        workbench_version="service-integration",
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
        vcur = verify.cursor()

        run = vcur.execute(
            """
            SELECT status_code, workbench_version
            FROM pricing.run
            WHERE run_id = ?
            """,
            result.run_id,
        ).fetchone()

        assert run.status_code == "COMPLETED"
        assert (
            run.workbench_version
            == "service-integration"
        )

        assert _count(
            vcur,
            "run_quote",
            "run_id",
            result.run_id,
        ) == 1

        assert _count(
            vcur,
            "run_member",
            "run_quote_id",
            result.run_quote_id,
        ) == 1

        assert _count(
            vcur,
            "member_pricing_result",
            "run_quote_id",
            result.run_quote_id,
        ) == 1

        assert _count(
            vcur,
            "pricing_result",
            "run_quote_id",
            result.run_quote_id,
        ) == 1

        assert _count(
            vcur,
            "run_status_event",
            "run_id",
            result.run_id,
        ) == 3

        premium = vcur.execute(
            """
            SELECT technical_premium
            FROM pricing.member_pricing_result
            WHERE run_quote_id = ?
            """,
            result.run_quote_id,
        ).fetchval()

        assert premium == Decimal("123.4568")

    finally:
        cleanup = verify.cursor()

        cleanup.execute(
            """
            DELETE FROM pricing.run_status_event
            WHERE run_id = ?
            """,
            result.run_id,
        )
        cleanup.execute(
            """
            DELETE FROM pricing.member_pricing_result
            WHERE run_quote_id = ?
            """,
            result.run_quote_id,
        )
        cleanup.execute(
            """
            DELETE FROM pricing.pricing_result
            WHERE run_quote_id = ?
            """,
            result.run_quote_id,
        )
        cleanup.execute(
            """
            DELETE FROM pricing.member_edit
            WHERE run_member_id IN (
                SELECT run_member_id
                FROM pricing.run_member
                WHERE run_quote_id = ?
            )
            """,
            result.run_quote_id,
        )
        cleanup.execute(
            """
            DELETE FROM pricing.run_member
            WHERE run_quote_id = ?
            """,
            result.run_quote_id,
        )
        cleanup.execute(
            """
            DELETE FROM pricing.run_quote
            WHERE run_id = ?
            """,
            result.run_id,
        )
        cleanup.execute(
            """
            DELETE FROM pricing.run
            WHERE run_id = ?
            """,
            result.run_id,
        )
        cleanup.execute(
            """
            DELETE FROM pricing.stored_object
            WHERE object_id = ?
            """,
            result.stored_object_ids[0],
        )

        verify.close()


def test_service_rolls_back_complete_graph_on_failure(
    db,
    seeded,
):
    # persist_pricing_execution opens an independent connection.
    # Commit only the prerequisite fixture graph so SQL Server can
    # validate its foreign keys without waiting on this connection.
    db.commit()

    correlation_id = str(uuid.uuid4())

    bad_request = PricingExecutionRequest(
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
        run_members=(
            PendingRunMember(
                local_member_key="member-1",
                record=RunMemberRecord(
                    run_quote_id=seeded["run"],
                    source_object_id=seeded[
                        "source_object"
                    ],
                    source_row_index=999,
                ),
            ),
        ),
        member_results=(
            PendingMemberResult(
                local_member_key="member-1",
                record=MemberPricingResult(
                    run_quote_id=seeded["run"],
                    run_member_id=1,
                    quote_product_id=str(
                        uuid.uuid4()
                    ),
                    technical_premium="100",
                ),
            ),
        ),
    )

    with pytest.raises(pyodbc.IntegrityError):
        persist_pricing_execution(
            _connection_string(),
            bad_request,
        )

    verify = pyodbc.connect(
        _connection_string(),
        autocommit=True,
    )

    try:
        count = verify.execute(
            """
            SELECT COUNT(*)
            FROM pricing.run
            WHERE correlation_id = ?
            """,
            correlation_id,
        ).fetchval()

        assert count == 0

    finally:
        verify.close()


def test_service_persists_ext_fc_rate_card_without_members(
    db,
    cur,
    seeded,
):
    family_id = cur.execute(
        """
        INSERT INTO pricing.product_family (
            code,
            display_name
        )
        OUTPUT INSERTED.product_family_id
        VALUES (?, 'Service Ext-FC Family')
        """,
        f"EF-{uuid.uuid4().hex[:18]}",
    ).fetchval()

    product_id = cur.execute(
        """
        INSERT INTO pricing.product (
            code,
            display_name,
            product_family_id,
            engine_product_code
        )
        OUTPUT INSERTED.product_id
        VALUES (?, 'Extended Family Cover', ?, ?)
        """,
        f"EP-{uuid.uuid4().hex[:18]}",
        family_id,
        f"EE-{uuid.uuid4().hex[:30]}",
    ).fetchval()

    quote_product_id = str(uuid.uuid4())

    cur.execute(
        """
        INSERT INTO pricing.quote_product (
            quote_product_id,
            quote_version_id,
            product_id,
            config_json,
            config_schema_version,
            config_hash
        )
        VALUES (?, ?, ?, '{}', '1.0', ?)
        """,
        quote_product_id,
        seeded["quote_version"],
        product_id,
        "e" * 64,
    )

    category_ids = {}

    for category_number in range(1, 7):
        scheme_category_id = str(uuid.uuid4())

        cur.execute(
            """
            INSERT INTO pricing.scheme_category (
                scheme_category_id,
                quote_version_id,
                category_number,
                category_name
            )
            VALUES (?, ?, ?, ?)
            """,
            scheme_category_id,
            seeded["quote_version"],
            category_number,
            f"Ext-FC Category {category_number}",
        )

        category_config_id = str(uuid.uuid4())

        cur.execute(
            """
            INSERT INTO pricing.category_config (
                category_config_id,
                quote_product_id,
                scheme_category_id,
                config_json,
                config_schema_version,
                config_hash
            )
            VALUES (?, ?, ?, '{}', '1.0', ?)
            """,
            category_config_id,
            quote_product_id,
            scheme_category_id,
            "f" * 64,
        )

        category_ids[
            category_number
        ] = category_config_id

    # The service opens an independent SQL connection.
    db.commit()

    ext_fc_rows = tuple(
        ExtFCRateResult(
            run_quote_id=seeded["run"],
            quote_product_id=quote_product_id,
            category_config_id=category_ids[
                category_number
            ],
            relative_type="Parent",
            band_index=band_index,
            start_age=20 + band_index * 10,
            end_age=29 + band_index * 10,
            cover=(
                10_000
                + category_number
                + band_index
            ),
            risk_premium_per_life_pm=(
                "12.123456785"
            ),
        )
        for category_number in range(1, 7)
        for band_index in range(5)
    )

    result = persist_pricing_execution(
        _connection_string(),
        PricingExecutionRequest(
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
            quote_version_id=seeded[
                "quote_version"
            ],
            batch_slot=1,
            ext_fc_rate_results=ext_fc_rows,
            requested_by=seeded["staff"],
            workbench_version=(
                "ext-fc-service-integration"
            ),
        ),
    )

    verify = pyodbc.connect(
        _connection_string(),
        autocommit=True,
    )

    try:
        vcur = verify.cursor()

        assert len(
            result.ext_fc_rate_result_ids
        ) == 30

        assert _count(
            vcur,
            "ext_fc_rate_result",
            "run_quote_id",
            result.run_quote_id,
        ) == 30

        assert _count(
            vcur,
            "run_member",
            "run_quote_id",
            result.run_quote_id,
        ) == 0

        rate = vcur.execute(
            """
            SELECT TOP (1)
                risk_premium_per_life_pm
            FROM pricing.ext_fc_rate_result
            WHERE run_quote_id = ?
            ORDER BY ext_fc_rate_result_id
            """,
            result.run_quote_id,
        ).fetchval()

        assert rate == Decimal(
            "12.12345679"
        )

    finally:
        cleanup = verify.cursor()

        cleanup.execute(
            """
            DELETE FROM pricing.run_status_event
            WHERE run_id = ?
            """,
            result.run_id,
        )
        cleanup.execute(
            """
            DELETE FROM pricing.ext_fc_rate_result
            WHERE run_quote_id = ?
            """,
            result.run_quote_id,
        )
        cleanup.execute(
            """
            DELETE FROM pricing.run_quote
            WHERE run_id = ?
            """,
            result.run_id,
        )
        cleanup.execute(
            """
            DELETE FROM pricing.run
            WHERE run_id = ?
            """,
            result.run_id,
        )

        verify.close()


def test_bulk_service_failure_rolls_back_complete_graph(
    db,
    cur,
    seeded,
):
    family_id = cur.execute(
        """
        INSERT INTO pricing.product_family (
            code,
            display_name
        )
        OUTPUT INSERTED.product_family_id
        VALUES (?, 'Bulk Service Family')
        """,
        f"BSF-{uuid.uuid4().hex[:16]}",
    ).fetchval()

    product_id = cur.execute(
        """
        INSERT INTO pricing.product (
            code,
            display_name,
            product_family_id,
            engine_product_code
        )
        OUTPUT INSERTED.product_id
        VALUES (?, 'Bulk Service Product', ?, ?)
        """,
        f"BSP-{uuid.uuid4().hex[:16]}",
        family_id,
        f"BSE-{uuid.uuid4().hex[:30]}",
    ).fetchval()

    quote_product_id = str(uuid.uuid4())

    cur.execute(
        """
        INSERT INTO pricing.quote_product (
            quote_product_id,
            quote_version_id,
            product_id,
            config_json,
            config_schema_version,
            config_hash
        )
        VALUES (?, ?, ?, '{}', '1.0', ?)
        """,
        quote_product_id,
        seeded["quote_version"],
        product_id,
        "c" * 64,
    )

    db.commit()

    correlation_id = str(uuid.uuid4())

    pending_member = PendingRunMember(
        local_member_key="member-1",
        record=RunMemberRecord(
            run_quote_id=seeded["run"],
            source_object_id=seeded[
                "source_object"
            ],
            source_row_index=500,
            raw_member_json=(
                '{"annual_salary":100000}'
            ),
        ),
    )

    duplicate_result = PendingMemberResult(
        local_member_key="member-1",
        record=MemberPricingResult(
            run_quote_id=seeded["run"],
            run_member_id=1,
            quote_product_id=quote_product_id,
            technical_premium="100.00",
        ),
    )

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
        quote_version_id=seeded[
            "quote_version"
        ],
        batch_slot=1,
        correlation_id=correlation_id,
        run_members=(
            pending_member,
        ),
        member_results=(
            duplicate_result,
            duplicate_result,
        ),
    )

    with pytest.raises(Exception):
        persist_pricing_execution(
            _connection_string(),
            request,
        )

    verify = pyodbc.connect(
        _connection_string(),
        autocommit=True,
    )

    try:
        vcur = verify.cursor()

        run_count = vcur.execute(
            """
            SELECT COUNT(*)
            FROM pricing.run
            WHERE correlation_id = ?
            """,
            correlation_id,
        ).fetchval()

        assert run_count == 0

        # If rollback is complete there is no run, therefore no
        # run_quote/run_member/member-result descendant can survive.
        orphan_results = vcur.execute(
            """
            SELECT COUNT(*)
            FROM pricing.member_pricing_result r
            JOIN pricing.run_quote rq
                ON rq.run_quote_id = r.run_quote_id
            JOIN pricing.run x
                ON x.run_id = rq.run_id
            WHERE x.correlation_id = ?
            """,
            correlation_id,
        ).fetchval()

        assert orphan_results == 0

    finally:
        verify.close()
