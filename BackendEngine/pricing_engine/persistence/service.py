"""Transaction orchestration for one already-priced quote execution.

This module does not load CTRs, calculate premiums, resolve member matches,
or upload files. It coordinates already-resolved persistence DTOs through
one database transaction.
"""

from __future__ import annotations

from dataclasses import dataclass
from typing import Sequence
from uuid import UUID

from .connection import connect_transaction
from .ext_fc import (
    ExtFCRateResult,
    add_ext_fc_rate_result,
)
from .members import (
    MemberEditRecord,
    RunMemberRecord,
    add_member_edit,
    add_run_members_bulk,
)
from .objects import StoredObject, register_stored_object
from .results import (
    AggregatePricingResult,
    MemberPricingResult,
    add_aggregate_pricing_result,
    add_member_pricing_results_bulk,
)
from .runs import (
    RunVersions,
    append_status_event,
    complete_run,
    complete_run_quote,
    create_run,
    create_run_quote,
)


def _uuid_text(value: UUID | str) -> str:
    return str(UUID(str(value)))


@dataclass(frozen=True, slots=True)
class PendingInputObject:
    """Stored object resolved to a transaction-local key."""

    local_object_key: str
    record: StoredObject

    def __post_init__(self) -> None:
        if not self.local_object_key.strip():
            raise ValueError(
                "local_object_key must not be empty"
            )


@dataclass(frozen=True, slots=True)
class PendingRunMember:
    """One member occurrence plus results referring to its local key."""

    local_member_key: str
    record: RunMemberRecord
    local_object_key: str | None = None

    def __post_init__(self) -> None:
        if not self.local_member_key.strip():
            raise ValueError(
                "local_member_key must not be empty"
            )

        if (
            self.local_object_key is not None
            and not self.local_object_key.strip()
        ):
            raise ValueError(
                "local_object_key must not be empty when supplied"
            )


@dataclass(frozen=True, slots=True)
class PendingMemberResult:
    """Member result awaiting run-member ID resolution."""

    local_member_key: str
    record: MemberPricingResult


@dataclass(frozen=True, slots=True)
class PendingMemberEdit:
    """Member edit awaiting run-member ID resolution."""

    local_member_key: str
    record: MemberEditRecord


@dataclass(frozen=True, slots=True)
class PricingExecutionRequest:
    """Fully mapped command for one quote execution."""

    versions: RunVersions
    quote_version_id: UUID | str
    batch_slot: int
    input_objects: tuple[StoredObject, ...] = ()
    pending_input_objects: tuple[PendingInputObject, ...] = ()
    run_members: tuple[PendingRunMember, ...] = ()
    member_results: tuple[PendingMemberResult, ...] = ()
    aggregate_results: tuple[AggregatePricingResult, ...] = ()
    ext_fc_rate_results: tuple[ExtFCRateResult, ...] = ()
    member_edits: tuple[PendingMemberEdit, ...] = ()
    requested_by: UUID | str | None = None
    workbench_version: str | None = None
    correlation_id: UUID | str | None = None

    def __post_init__(self) -> None:
        if not 1 <= self.batch_slot <= 6:
            raise ValueError("batch_slot must be between 1 and 6")

        object_keys = [
            item.local_object_key
            for item in self.pending_input_objects
        ]

        if len(object_keys) != len(set(object_keys)):
            raise ValueError(
                "local_object_key values must be unique"
            )

        available_object_keys = set(object_keys)

        for item in self.run_members:
            if (
                item.local_object_key is not None
                and item.local_object_key
                not in available_object_keys
            ):
                raise ValueError(
                    "Run member refers to unknown local_object_key: "
                    f"{item.local_object_key}"
                )

        member_keys = [
            item.local_member_key
            for item in self.run_members
        ]

        if any(not key.strip() for key in member_keys):
            raise ValueError(
                "local_member_key must not be empty"
            )

        if len(member_keys) != len(set(member_keys)):
            raise ValueError(
                "local_member_key values must be unique"
            )

        available = set(member_keys)

        for item in self.member_results:
            if item.local_member_key not in available:
                raise ValueError(
                    "Member result refers to unknown local_member_key: "
                    f"{item.local_member_key}"
                )

        for item in self.member_edits:
            if item.local_member_key not in available:
                raise ValueError(
                    "Member edit refers to unknown local_member_key: "
                    f"{item.local_member_key}"
                )


@dataclass(frozen=True, slots=True)
class PricingExecutionResult:
    run_id: str
    run_quote_id: str
    status_code: str
    stored_object_ids: tuple[str, ...]
    run_member_ids: dict[str, int]
    member_result_count: int
    aggregate_result_ids: tuple[int, ...]
    ext_fc_rate_result_ids: tuple[int, ...]
    member_edit_ids: tuple[int, ...]


def _replace_run_member_id(
    record: MemberPricingResult,
    run_member_id: int,
) -> MemberPricingResult:
    return MemberPricingResult(
        run_quote_id=record.run_quote_id,
        run_member_id=run_member_id,
        quote_product_id=record.quote_product_id,
        category_config_id=record.category_config_id,
        rate_basic=record.rate_basic,
        pre_tax_cover=record.pre_tax_cover,
        total_cover=record.total_cover,
        technical_premium=record.technical_premium,
        co_premium=record.co_premium,
        waiver_premium=record.waiver_premium,
        prb_premium=record.prb_premium,
        qx=record.qx,
        profit_margin_amount=record.profit_margin_amount,
        total_annual_premium=record.total_annual_premium,
        reporting_incidence=record.reporting_incidence,
        result_json=record.result_json,
    )


def _replace_edit_run_member_id(
    record: MemberEditRecord,
    run_member_id: int,
) -> MemberEditRecord:
    return MemberEditRecord(
        run_member_id=run_member_id,
        field_name=record.field_name,
        edit_source_code=record.edit_source_code,
        edit_status_code=record.edit_status_code,
        old_value_json=record.old_value_json,
        new_value_json=record.new_value_json,
        rule_code=record.rule_code,
        model_version=record.model_version,
        created_by=record.created_by,
        decided_by=record.decided_by,
    )


def persist_pricing_execution_cursor(
    cursor,
    request: PricingExecutionRequest,
) -> PricingExecutionResult:
    """Persist one quote execution using the caller's SQL transaction."""

    legacy_object_ids = tuple(
        register_stored_object(cursor, item)
        for item in request.input_objects
    )

    keyed_object_pairs = [
        (
            pending.local_object_key,
            register_stored_object(
                cursor,
                pending.record,
            ),
        )
        for pending in request.pending_input_objects
    ]

    object_id_by_key = dict(
        keyed_object_pairs
    )

    object_ids = (
        legacy_object_ids
        + tuple(
            object_id
            for _, object_id
            in keyed_object_pairs
        )
    )

    run_id = create_run(
        cursor,
        request.versions,
        correlation_id=request.correlation_id,
        requested_by=request.requested_by,
        workbench_version=request.workbench_version,
    )

    run_quote_id = create_run_quote(
        cursor,
        run_id=run_id,
        quote_version_id=request.quote_version_id,
        batch_slot=request.batch_slot,
    )

    append_status_event(
        cursor,
        run_id=run_id,
        run_quote_id=run_quote_id,
        status_code="QUEUED",
        sequence_number=1,
        created_by=request.requested_by,
    )

    append_status_event(
        cursor,
        run_id=run_id,
        run_quote_id=run_quote_id,
        status_code="PERSISTING",
        sequence_number=2,
        created_by=request.requested_by,
    )

    persisted_run_members = []

    for pending in request.run_members:
        record = pending.record

        persisted_run_members.append(
            RunMemberRecord(
                run_quote_id=run_quote_id,
                member_id=record.member_id,
                source_object_id=(
                    object_id_by_key[
                        pending.local_object_key
                    ]
                    if pending.local_object_key
                    is not None
                    else record.source_object_id
                ),
                source_row_index=record.source_row_index,
                source_role_code=record.source_role_code,
                raw_member_json=record.raw_member_json,
                scheme_category_id=record.scheme_category_id,
                match_method_code=record.match_method_code,
                match_confidence=record.match_confidence,
            )
        )

    generated_member_ids = add_run_members_bulk(
        cursor,
        persisted_run_members,
    )

    run_member_ids = {
        pending.local_member_key: run_member_id
        for pending, run_member_id in zip(
            request.run_members,
            generated_member_ids,
            strict=True,
        )
    }

    mapped_member_results = []

    for pending in request.member_results:
        run_member_id = run_member_ids[
            pending.local_member_key
        ]

        mapped_member_results.append(
            _replace_run_member_id(
                MemberPricingResult(
                    run_quote_id=run_quote_id,
                    run_member_id=pending.record.run_member_id,
                    quote_product_id=pending.record.quote_product_id,
                    category_config_id=pending.record.category_config_id,
                    rate_basic=pending.record.rate_basic,
                    pre_tax_cover=pending.record.pre_tax_cover,
                    total_cover=pending.record.total_cover,
                    technical_premium=pending.record.technical_premium,
                    co_premium=pending.record.co_premium,
                    waiver_premium=pending.record.waiver_premium,
                    prb_premium=pending.record.prb_premium,
                    qx=pending.record.qx,
                    profit_margin_amount=pending.record.profit_margin_amount,
                    total_annual_premium=pending.record.total_annual_premium,
                    reporting_incidence=pending.record.reporting_incidence,
                    result_json=pending.record.result_json,
                ),
                run_member_id,
            )
        )

    member_result_count = (
        add_member_pricing_results_bulk(
            cursor,
            mapped_member_results,
        )
    )

    aggregate_result_ids = []

    for record in request.aggregate_results:
        mapped = AggregatePricingResult(
            run_quote_id=run_quote_id,
            quote_product_id=record.quote_product_id,
            quote_context_code=record.quote_context_code,
            number_of_members=record.number_of_members,
            config_hash=record.config_hash,
            category_config_id=record.category_config_id,
            gross_premium=record.gross_premium,
            net_premium=record.net_premium,
            admin_fees=record.admin_fees,
            profit_fees=record.profit_fees,
            co_premium=record.co_premium,
            ctc_premium=record.ctc_premium,
            pro_premium=record.pro_premium,
            average_age=record.average_age,
            gender_split_json=record.gender_split_json,
            total_salary=record.total_salary,
            total_cover=record.total_cover,
            incidence_tech=record.incidence_tech,
            acaf_tech=record.acaf_tech,
            annuity_tech=record.annuity_tech,
        )

        aggregate_result_ids.append(
            add_aggregate_pricing_result(
                cursor,
                mapped,
            )
        )


    ext_fc_rate_result_ids = []

    for record in request.ext_fc_rate_results:
        mapped = ExtFCRateResult(
            run_quote_id=run_quote_id,
            quote_product_id=record.quote_product_id,
            category_config_id=record.category_config_id,
            relative_type=record.relative_type,
            band_index=record.band_index,
            start_age=record.start_age,
            end_age=record.end_age,
            cover=record.cover,
            risk_premium_per_life_pm=(
                record.risk_premium_per_life_pm
            ),
        )

        ext_fc_rate_result_ids.append(
            add_ext_fc_rate_result(
                cursor,
                mapped,
            )
        )

    member_edit_ids = []

    for pending in request.member_edits:
        run_member_id = run_member_ids[
            pending.local_member_key
        ]

        member_edit_ids.append(
            add_member_edit(
                cursor,
                _replace_edit_run_member_id(
                    pending.record,
                    run_member_id,
                ),
            )
        )

    complete_run_quote(
        cursor,
        run_quote_id=run_quote_id,
        status_code="COMPLETED",
    )

    append_status_event(
        cursor,
        run_id=run_id,
        run_quote_id=run_quote_id,
        status_code="COMPLETED",
        sequence_number=3,
        created_by=request.requested_by,
    )

    final_status = complete_run(
        cursor,
        run_id=run_id,
    )

    return PricingExecutionResult(
        run_id=_uuid_text(run_id),
        run_quote_id=_uuid_text(run_quote_id),
        status_code=final_status,
        stored_object_ids=object_ids,
        run_member_ids=run_member_ids,
        member_result_count=member_result_count,
        aggregate_result_ids=tuple(
            aggregate_result_ids
        ),
        ext_fc_rate_result_ids=tuple(
            ext_fc_rate_result_ids
        ),
        member_edit_ids=tuple(member_edit_ids),
    )

def persist_pricing_execution(
    connection_string: str,
    request: PricingExecutionRequest,
) -> PricingExecutionResult:
    """Persist one quote execution atomically.

    Any exception raised by object, run, member, result, or edit persistence
    causes connect_transaction() to roll back the complete operation.
    """
    with connect_transaction(
        connection_string
    ) as connection:
        return persist_pricing_execution_cursor(
            connection.cursor(),
            request,
        )
