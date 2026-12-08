"""Build one persistence-service command from already-priced engine output.

Quote/version/product/category registration is intentionally outside this
module. This module accepts those resolved immutable IDs and prepares only
the execution graph owned by PricingExecutionRequest.
"""

from __future__ import annotations

import json
from typing import Mapping
from uuid import UUID

import polars as pl

from .mapper import (
    map_ext_fc_results,
    map_member_result,
    resolve_member_source_role,
)
from .members import RunMemberRecord
from .objects import StoredObject
from .runs import RunVersions
from .service import (
    PendingInputObject,
    PendingMemberResult,
    PendingRunMember,
    PricingExecutionRequest,
)


EXT_FC_PRODUCT = "ext_fc"


def _canonical_member_json(
    row: Mapping,
) -> str:
    return json.dumps(
        dict(row),
        default=str,
        ensure_ascii=False,
        sort_keys=True,
        separators=(",", ":"),
    )


def _required_member_roles(
    ctr,
    all_results: Mapping[str, pl.DataFrame],
) -> tuple[str, ...]:
    roles = {
        resolve_member_source_role(
            product_key,
            ctr,
        )
        for product_key, frame
        in all_results.items()
        if (
            product_key != EXT_FC_PRODUCT
            and "member_no" in frame.columns
        )
    }

    return tuple(sorted(roles))


def prepare_pricing_execution(
    *,
    ctr,
    all_results: Mapping[str, pl.DataFrame],
    versions: RunVersions,
    quote_version_id: UUID | str,
    quote_product_ids: Mapping[str, UUID | str],
    category_config_ids: Mapping[
        str,
        Mapping[int, UUID | str],
    ],
    source_objects: Mapping[
        str,
        StoredObject,
    ],
    batch_slot: int = 1,
    requested_by: UUID | str | None = None,
    workbench_version: str | None = None,
    correlation_id: UUID | str | None = None,
) -> PricingExecutionRequest:
    """Prepare the complete already-priced execution command.

    The function performs no SQL and does not price anything.
    """
    result_products = set(
        all_results
    )

    unknown_results = (
        result_products
        - set(quote_product_ids)
    )

    if unknown_results:
        raise KeyError(
            "Missing quote_product_id values for: "
            + ", ".join(
                sorted(unknown_results)
            )
        )

    missing_category_maps = (
        result_products
        - set(category_config_ids)
    )

    if missing_category_maps:
        raise KeyError(
            "Missing category_config_id maps for: "
            + ", ".join(
                sorted(missing_category_maps)
            )
        )

    required_roles = _required_member_roles(
        ctr,
        all_results,
    )

    missing_roles = (
        set(required_roles)
        - set(source_objects)
    )

    if missing_roles:
        raise KeyError(
            "Missing source objects for roles: "
            + ", ".join(
                sorted(missing_roles)
            )
        )

    pending_objects = tuple(
        PendingInputObject(
            local_object_key=role,
            record=source_objects[role],
        )
        for role in required_roles
    )

    run_members = []

    for role in required_roles:
        frame = ctr.members.get(role)

        if frame is None:
            raise KeyError(
                f"CTR does not contain member role: {role}"
            )

        for source_row_index, row in enumerate(
            frame.iter_rows(named=True)
        ):
            member_no = source_row_index + 1

            run_members.append(
                PendingRunMember(
                    local_member_key=(
                        f"{role}:{member_no}"
                    ),
                    local_object_key=role,
                    record=RunMemberRecord(
                        # Transaction-scoped IDs are replaced by
                        # persist_pricing_execution().
                        run_quote_id=quote_version_id,
                        source_object_id=quote_version_id,
                        source_row_index=(
                            source_row_index
                        ),
                        source_role_code=role,
                        raw_member_json=(
                            _canonical_member_json(
                                row
                            )
                        ),
                    ),
                )
            )

    member_results = []
    ext_fc_results = []

    for product_key, frame in (
        all_results.items()
    ):
        quote_product_id = str(
            quote_product_ids[
                product_key
            ]
        )

        product_categories = (
            category_config_ids[
                product_key
            ]
        )

        if product_key == EXT_FC_PRODUCT:
            ext_fc_results.extend(
                map_ext_fc_results(
                    frame,
                    run_quote_id=str(
                        quote_version_id
                    ),
                    quote_product_id=(
                        quote_product_id
                    ),
                    category_config_ids={
                        int(category): str(
                            config_id
                        )
                        for category, config_id
                        in product_categories.items()
                    },
                )
            )
            continue

        if "member_no" not in frame.columns:
            raise ValueError(
                f"Priced product {product_key!r} "
                "does not have member_no"
            )

        role = resolve_member_source_role(
            product_key,
            ctr,
        )

        source_frame = ctr.members.get(
            role
        )

        if source_frame is None:
            raise KeyError(
                f"CTR does not contain member role: {role}"
            )

        for row in frame.iter_rows(
            named=True
        ):
            raw_member_no = row.get(
                "member_no"
            )

            if raw_member_no is None:
                continue

            member_no = int(
                raw_member_no
            )

            if not 1 <= member_no <= source_frame.height:
                raise IndexError(
                    f"{product_key} member_no "
                    f"{member_no} is outside {role} "
                    f"population 1..{source_frame.height}"
                )

            raw_category_number = row.get(
                "category_number"
            )

            category_config_id = None

            if raw_category_number is not None:
                category_number = int(
                    raw_category_number
                )

                category_id = (
                    product_categories.get(
                        category_number
                    )
                )

                if category_id is None:
                    raise KeyError(
                        "Missing category_config_id "
                        f"for {product_key} "
                        f"category {category_number}"
                    )

                category_config_id = str(
                    category_id
                )

            mapped = map_member_result(
                row,
                run_quote_id=str(
                    quote_version_id
                ),
                run_member_id=1,
                quote_product_id=(
                    quote_product_id
                ),
                category_config_id=(
                    category_config_id
                ),
            )

            member_results.append(
                PendingMemberResult(
                    local_member_key=(
                        f"{role}:{member_no}"
                    ),
                    record=mapped,
                )
            )

    return PricingExecutionRequest(
        versions=versions,
        quote_version_id=quote_version_id,
        batch_slot=batch_slot,
        pending_input_objects=(
            pending_objects
        ),
        run_members=tuple(
            run_members
        ),
        member_results=tuple(
            member_results
        ),
        ext_fc_rate_results=tuple(
            ext_fc_results
        ),
        requested_by=requested_by,
        workbench_version=workbench_version,
        correlation_id=correlation_id,
    )
