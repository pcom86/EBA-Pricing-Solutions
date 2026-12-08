from __future__ import annotations

import uuid
from uuid import UUID

import pytest

from BackendEngine.pricing_engine.persistence.hashing import (
    object_locator_hash,
)
from BackendEngine.pricing_engine.persistence.objects import (
    StoredObject,
    register_stored_object,
)
from BackendEngine.pricing_engine.persistence.runs import (
    RunVersions,
    append_status_event,
    complete_run,
    complete_run_quote,
    create_run,
    create_run_quote,
)

pytestmark = pytest.mark.integration


def test_new_persistence_adapter_round_trip(cur, seeded):
    # ---------------------------------------------------------------
    # 1. Immutable object registration is idempotent.
    # ---------------------------------------------------------------

    bucket = "gap-pricing-test"
    object_key = f"adapter/{uuid.uuid4()}/input.json"
    version_id = "v1"

    item = StoredObject(
        bucket=bucket,
        object_key=object_key,
        version_id=version_id,
        zone="INPUT",
        object_type_code="CTR",
        content_type="application/json",
        size_bytes=123,
        sha256="a" * 64,
        original_name="input.json",
        created_by=seeded["staff"],
    )

    object_id_1 = register_stored_object(cur, item)
    object_id_2 = register_stored_object(cur, item)

    assert object_id_1 == object_id_2

    stored = cur.execute(
        """
        SELECT
            object_id,
            object_locator_hash,
            bucket,
            object_key,
            version_id,
            sha256
        FROM pricing.stored_object
        WHERE object_id = ?
        """,
        object_id_1,
    ).fetchone()

    assert stored is not None
    assert UUID(str(stored.object_id)) == UUID(object_id_1)
    assert bytes(stored.object_locator_hash) == object_locator_hash(
        bucket,
        object_key,
        version_id,
    )
    assert stored.bucket == bucket
    assert stored.object_key == object_key
    assert stored.version_id == version_id
    assert stored.sha256 == "a" * 64

    # ---------------------------------------------------------------
    # 2. Create a new run through the adapter.
    # ---------------------------------------------------------------

    versions = RunVersions(
        engine_version_id=seeded["engine_version"],
        basis_version_id=seeded["basis_version"],
        assumption_version_id=seeded["assumption_version"],
    )

    run_id = create_run(
        cur,
        versions,
        requested_by=seeded["staff"],
        workbench_version="integration-test",
    )

    run = cur.execute(
        """
        SELECT
            status_code,
            engine_version_id,
            basis_version_id,
            assumption_version_id,
            workbench_version
        FROM pricing.run
        WHERE run_id = ?
        """,
        run_id,
    ).fetchone()

    assert run is not None
    assert run.status_code == "QUEUED"
    assert UUID(str(run.engine_version_id)) == UUID(seeded["engine_version"])
    assert UUID(str(run.basis_version_id)) == UUID(seeded["basis_version"])
    assert UUID(str(run.assumption_version_id)) == UUID(seeded["assumption_version"])
    assert run.workbench_version == "integration-test"

    # ---------------------------------------------------------------
    # 3. Create first quote execution.
    # ---------------------------------------------------------------

    run_quote_1 = create_run_quote(
        cur,
        run_id=run_id,
        quote_version_id=seeded["quote_version"],
        batch_slot=1,
    )

    append_status_event(
        cur,
        run_id=run_id,
        run_quote_id=run_quote_1,
        status_code="QUEUED",
        sequence_number=1,
        created_by=seeded["staff"],
    )

    append_status_event(
        cur,
        run_id=run_id,
        run_quote_id=run_quote_1,
        status_code="PRICING",
        sequence_number=2,
        created_by=seeded["staff"],
    )

    complete_run_quote(
        cur,
        run_quote_id=run_quote_1,
        status_code="COMPLETED",
    )

    # ---------------------------------------------------------------
    # 4. Create a second quote version and failed quote execution.
    #    This gives one COMPLETED + one FAILED execution.
    # ---------------------------------------------------------------

    quote_version_2 = str(uuid.uuid4())

    cur.execute(
        """
        INSERT INTO pricing.quote_version (
            quote_version_id,
            quote_id,
            version_number,
            calculation_date,
            quote_context_code,
            status_code,
            config_schema_version,
            config_hash,
            created_by
        )
        VALUES (
            ?,
            ?,
            2,
            CAST(GETUTCDATE() AS date),
            'TECHNICAL',
            'VALIDATED',
            '1.0',
            ?,
            ?
        )
        """,
        quote_version_2,
        seeded["quote"],
        "b" * 64,
        seeded["staff"],
    )

    run_quote_2 = create_run_quote(
        cur,
        run_id=run_id,
        quote_version_id=quote_version_2,
        batch_slot=2,
    )

    append_status_event(
        cur,
        run_id=run_id,
        run_quote_id=run_quote_2,
        status_code="QUEUED",
        sequence_number=3,
        created_by=seeded["staff"],
    )

    complete_run_quote(
        cur,
        run_quote_id=run_quote_2,
        status_code="FAILED",
        error_summary="Synthetic integration failure",
    )

    append_status_event(
        cur,
        run_id=run_id,
        run_quote_id=run_quote_2,
        status_code="FAILED",
        sequence_number=4,
        created_by=seeded["staff"],
    )

    # ---------------------------------------------------------------
    # 5. Derive overall run result.
    # ---------------------------------------------------------------

    final_status = complete_run(
        cur,
        run_id=run_id,
    )

    assert final_status == "PARTIAL"

    persisted_run = cur.execute(
        """
        SELECT status_code, completed_at
        FROM pricing.run
        WHERE run_id = ?
        """,
        run_id,
    ).fetchone()

    assert persisted_run.status_code == "PARTIAL"
    assert persisted_run.completed_at is not None

    # ---------------------------------------------------------------
    # 6. Verify independently persisted quote states.
    # ---------------------------------------------------------------

    quote_states = cur.execute(
        """
        SELECT batch_slot, status_code, completed_at, error_summary
        FROM pricing.run_quote
        WHERE run_id = ?
        ORDER BY batch_slot
        """,
        run_id,
    ).fetchall()

    assert len(quote_states) == 2

    assert quote_states[0].batch_slot == 1
    assert quote_states[0].status_code == "COMPLETED"
    assert quote_states[0].completed_at is not None
    assert quote_states[0].error_summary is None

    assert quote_states[1].batch_slot == 2
    assert quote_states[1].status_code == "FAILED"
    assert quote_states[1].completed_at is not None
    assert quote_states[1].error_summary == "Synthetic integration failure"

    # ---------------------------------------------------------------
    # 7. Verify append-only status history.
    # ---------------------------------------------------------------

    events = cur.execute(
        """
        SELECT
            sequence_number,
            status_code,
            run_quote_id
        FROM pricing.run_status_event
        WHERE run_id = ?
        ORDER BY sequence_number
        """,
        run_id,
    ).fetchall()

    assert [
        (row.sequence_number, row.status_code)
        for row in events
    ] == [
        (1, "QUEUED"),
        (2, "PRICING"),
        (3, "QUEUED"),
        (4, "FAILED"),
    ]

    # The surrounding db fixture performs a rollback, so none of these
    # synthetic records survive the test.
