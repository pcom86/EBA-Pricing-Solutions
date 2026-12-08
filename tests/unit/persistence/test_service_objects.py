from __future__ import annotations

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
)


UUID_1 = "00000000-0000-0000-0000-000000000001"
UUID_2 = "00000000-0000-0000-0000-000000000002"
UUID_3 = "00000000-0000-0000-0000-000000000003"
UUID_4 = "00000000-0000-0000-0000-000000000004"


def _versions():
    return RunVersions(
        engine_version_id=UUID_1,
        basis_version_id=UUID_2,
        assumption_version_id=UUID_3,
    )


def _object(key):
    return PendingInputObject(
        local_object_key=key,
        record=StoredObject(
            bucket="test",
            object_key=f"{key}.json",
            version_id="v1",
            zone="INPUT",
            object_type_code="JSON",
            size_bytes=1,
            sha256="a" * 64,
        ),
    )


def test_pending_object_rejects_empty_key():
    with pytest.raises(ValueError):
        PendingInputObject(
            local_object_key=" ",
            record=_object("x").record,
        )


def test_request_rejects_duplicate_object_keys():
    with pytest.raises(ValueError):
        PricingExecutionRequest(
            versions=_versions(),
            quote_version_id=UUID_4,
            batch_slot=1,
            pending_input_objects=(
                _object("gla"),
                _object("gla"),
            ),
        )


def test_request_rejects_unknown_member_object_key():
    with pytest.raises(ValueError):
        PricingExecutionRequest(
            versions=_versions(),
            quote_version_id=UUID_4,
            batch_slot=1,
            pending_input_objects=(
                _object("gla"),
            ),
            run_members=(
                PendingRunMember(
                    local_member_key="m1",
                    local_object_key="missing",
                    record=RunMemberRecord(
                        run_quote_id=UUID_1,
                        source_object_id=UUID_2,
                        source_row_index=1,
                    ),
                ),
            ),
        )


def test_request_accepts_known_member_object_key():
    request = PricingExecutionRequest(
        versions=_versions(),
        quote_version_id=UUID_4,
        batch_slot=1,
        pending_input_objects=(
            _object("gla"),
        ),
        run_members=(
            PendingRunMember(
                local_member_key="m1",
                local_object_key="gla",
                record=RunMemberRecord(
                    run_quote_id=UUID_1,
                    source_object_id=UUID_2,
                    source_row_index=1,
                ),
            ),
        ),
    )

    assert (
        request.run_members[0].local_object_key
        == "gla"
    )
