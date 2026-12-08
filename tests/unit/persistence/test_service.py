from __future__ import annotations

import pytest

from BackendEngine.pricing_engine.persistence.members import (
    RunMemberRecord,
)
from BackendEngine.pricing_engine.persistence.results import (
    MemberPricingResult,
)
from BackendEngine.pricing_engine.persistence.runs import (
    RunVersions,
)
from BackendEngine.pricing_engine.persistence.service import (
    PendingMemberResult,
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


def _run_member(key: str):
    return PendingRunMember(
        local_member_key=key,
        record=RunMemberRecord(
            run_quote_id=UUID_1,
            source_object_id=UUID_2,
            source_row_index=1,
        ),
    )


def test_request_rejects_invalid_batch_slot():
    with pytest.raises(ValueError):
        PricingExecutionRequest(
            versions=_versions(),
            quote_version_id=UUID_4,
            batch_slot=7,
        )


def test_request_rejects_duplicate_local_member_keys():
    with pytest.raises(ValueError):
        PricingExecutionRequest(
            versions=_versions(),
            quote_version_id=UUID_4,
            batch_slot=1,
            run_members=(
                _run_member("m1"),
                _run_member("m1"),
            ),
        )


def test_request_rejects_unknown_result_member_key():
    with pytest.raises(ValueError):
        PricingExecutionRequest(
            versions=_versions(),
            quote_version_id=UUID_4,
            batch_slot=1,
            run_members=(
                _run_member("m1"),
            ),
            member_results=(
                PendingMemberResult(
                    local_member_key="missing",
                    record=MemberPricingResult(
                        run_quote_id=UUID_1,
                        run_member_id=1,
                        quote_product_id=UUID_2,
                    ),
                ),
            ),
        )


def test_valid_request_preserves_member_key_contract():
    request = PricingExecutionRequest(
        versions=_versions(),
        quote_version_id=UUID_4,
        batch_slot=1,
        run_members=(
            _run_member("m1"),
        ),
    )

    assert request.run_members[0].local_member_key == "m1"
