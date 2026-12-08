
"""
Read-only member-data lineage reconstruction and audit utilities.

This module never mutates Quote.members.

The authoritative Initial snapshot currently represents the master member
population. Therefore Stage 9 reconstructs Member Data only.

Some structural operations deliberately record provenance without embedding a
complete replacement dataset. Those operations are explicit reconstruction
boundaries rather than silently guessed/replayed.
"""

from copy import deepcopy

from rules.member_data import (
    MASTER_SHEET,
    MemberRow,
)
from core.member_lineage import (
    DECISION_ACCEPTED,
    DECISION_EDITED,
    DECISION_REJECTED,
    OPERATION_CELL_CHANGE,
    OPERATION_DUPLICATE_ROW_REMOVED,
    OPERATION_MEMBER_BOOK_COPIED,
    OPERATION_ROW_ADDED,
    OPERATION_ROW_REMOVED,
    OPERATION_SHEET_CLEARED,
    OPERATION_SHEET_DERIVED,
    OPERATION_SHEET_IMPORTED,
    OPERATION_SUGGESTION_DECISION,
    canonical_member_rows,
    hash_member_rows,
    initial_snapshot_rows,
)


BOUNDARY_OPERATIONS = {
    OPERATION_SHEET_IMPORTED,
    OPERATION_MEMBER_BOOK_COPIED,
}


def _substantive(rows):
    return [
        row
        for row in rows
        if not row.is_blank()
    ]


def _initial_member_rows(quote):
    """
    Rebuild detached MemberRow objects from the stored canonical Initial.
    """
    records = initial_snapshot_rows(quote)

    return [
        MemberRow(**deepcopy(record))
        for record in records
    ]


def _index(rows):
    """
    Stable row-id -> MemberRow mapping.
    """
    out = {}

    for row in rows:
        row_id = str(
            getattr(
                row,
                "member_row_id",
                "",
            )
            or ""
        ).strip()

        if not row_id:
            raise ValueError(
                "Reconstruction encountered a substantive row "
                "without member_row_id."
            )

        if row_id in out:
            raise ValueError(
                "Reconstruction encountered duplicate "
                f"member_row_id {row_id!r}."
            )

        out[row_id] = row

    return out


def _row_position(rows, member_row_id):
    for index, row in enumerate(rows):
        if (
            str(
                getattr(
                    row,
                    "member_row_id",
                    "",
                )
                or ""
            )
            == member_row_id
        ):
            return index

    return None


def _remove_row(rows, member_row_id):
    position = _row_position(
        rows,
        member_row_id,
    )

    if position is None:
        return False

    del rows[position]

    return True


def _apply_cell_value(
    rows,
    *,
    member_row_id,
    field_name,
    value,
):
    index = _index(rows)

    row = index.get(
        member_row_id
    )

    if row is None:
        raise ValueError(
            "Cell event references unknown member_row_id "
            f"{member_row_id!r}."
        )

    if not hasattr(row, field_name):
        raise ValueError(
            "Cell event references unknown MemberRow field "
            f"{field_name!r}."
        )

    setattr(
        row,
        field_name,
        deepcopy(value),
    )


def replay_master(quote):
    """
    Replay supported master-sheet lineage into a detached row list.

    Returns:
        {
            "status": "verified_candidate" | "boundary" | "no_initial",
            "rows": [...],
            "applied_event_ids": [...],
            "ignored_event_ids": [...],
            "boundary_event_ids": [...],
            "notes": [...],
        }

    "verified_candidate" means replay completed without a known structural
    boundary. The caller must still compare the result to current Final.
    """
    initial = initial_snapshot_rows(
        quote
    )

    if not initial:
        return {
            "status": "no_initial",
            "rows": [],
            "applied_event_ids": [],
            "ignored_event_ids": [],
            "boundary_event_ids": [],
            "notes": [
                "No Initial master snapshot is available."
            ],
        }

    rows = _initial_member_rows(
        quote
    )

    lineage = getattr(
        quote,
        "member_lineage",
        {},
    ) or {}

    events = deepcopy(
        lineage.get("changes")
        or []
    )

    applied = []
    ignored = []
    boundaries = []
    notes = []

    for event in events:
        event_id = event.get(
            "event_id"
        )

        operation = event.get(
            "operation"
        )

        sheet_name = event.get(
            "sheet_name"
        )

        # Product-sheet operations do not mutate the master reconstruction.
        if (
            sheet_name
            and sheet_name != MASTER_SHEET
        ):
            ignored.append(
                event_id
            )
            continue

        # Whole-book copy can change the master as well, so it is always a
        # boundary irrespective of sheet_name.
        if (
            operation
            == OPERATION_MEMBER_BOOK_COPIED
        ):
            boundaries.append(
                event_id
            )

            notes.append(
                "member_book_copied cannot be reconstructed from "
                "the sparse event alone because the complete source "
                "member book is not embedded in that event."
            )

            continue

        if (
            operation
            == OPERATION_SHEET_IMPORTED
            and sheet_name == MASTER_SHEET
        ):
            boundaries.append(
                event_id
            )

            notes.append(
                "master sheet_imported cannot be reconstructed from "
                "the structural event alone because the replacement "
                "dataset is not embedded in that event."
            )

            continue

        if operation == OPERATION_SHEET_DERIVED:
            ignored.append(
                event_id
            )
            continue

        if operation == OPERATION_CELL_CHANGE:
            _apply_cell_value(
                rows,
                member_row_id=event[
                    "member_row_id"
                ],
                field_name=event[
                    "field_name"
                ],
                value=event.get(
                    "final_value"
                ),
            )

            applied.append(
                event_id
            )

            continue

        if (
            operation
            == OPERATION_SUGGESTION_DECISION
        ):
            decision = event.get(
                "decision"
            )

            if decision == DECISION_REJECTED:
                # Explicitly reviewed, but working state is unchanged.
                applied.append(
                    event_id
                )
                continue

            if decision in {
                DECISION_ACCEPTED,
                DECISION_EDITED,
            }:
                _apply_cell_value(
                    rows,
                    member_row_id=event[
                        "member_row_id"
                    ],
                    field_name=event[
                        "field_name"
                    ],
                    value=event.get(
                        "final_value"
                    ),
                )

                applied.append(
                    event_id
                )

                continue

            raise ValueError(
                "Unsupported suggestion decision during replay: "
                f"{decision!r}"
            )

        if operation == OPERATION_ROW_ADDED:
            row_id = str(
                event.get(
                    "member_row_id"
                )
                or ""
            )

            if not row_id:
                raise ValueError(
                    "row_added event has no member_row_id."
                )

            if _row_position(
                rows,
                row_id,
            ) is None:
                metadata = (
                    event.get("metadata")
                    or {}
                )

                row = MemberRow(
                    member_row_id=row_id,
                    row_origin=str(
                        metadata.get(
                            "row_origin"
                        )
                        or ""
                    ),
                )

                rows.append(
                    row
                )

            applied.append(
                event_id
            )

            continue

        if operation in {
            OPERATION_ROW_REMOVED,
            OPERATION_DUPLICATE_ROW_REMOVED,
        }:
            removed = _remove_row(
                rows,
                str(
                    event.get(
                        "member_row_id"
                    )
                    or ""
                ),
            )

            if not removed:
                raise ValueError(
                    f"{operation} references a row not present "
                    "in the reconstruction."
                )

            applied.append(
                event_id
            )

            continue

        if operation == OPERATION_SHEET_CLEARED:
            rows = []

            applied.append(
                event_id
            )

            continue

        raise ValueError(
            "Unsupported lineage operation during master replay: "
            f"{operation!r}"
        )

    return {
        "status": (
            "boundary"
            if boundaries
            else "verified_candidate"
        ),
        "rows": rows,
        "applied_event_ids": applied,
        "ignored_event_ids": ignored,
        "boundary_event_ids": boundaries,
        "notes": notes,
    }


def compare_replayed_master_to_current(quote):
    """
    Compare replayed master to the actual current master sheet.

    Does not mutate either source.

    Returns status:
        verified
        mismatch
        boundary
        no_initial
    """
    replay = replay_master(
        quote
    )

    if replay["status"] == "no_initial":
        return {
            **replay,
            "status": "no_initial",
            "matches_current": None,
            "replayed_hash": None,
            "current_hash": None,
            "replayed_row_count": 0,
            "current_row_count": len(
                _substantive(
                    quote.members.get(
                        MASTER_SHEET,
                        [],
                    )
                )
            ),
        }

    replay_rows = replay[
        "rows"
    ]

    current_rows = _substantive(
        quote.members.get(
            MASTER_SHEET,
            [],
        )
    )

    replayed_hash = hash_member_rows(
        replay_rows
    )

    current_hash = hash_member_rows(
        current_rows
    )

    matches = (
        canonical_member_rows(
            replay_rows
        )
        == canonical_member_rows(
            current_rows
        )
    )

    if replay["status"] == "boundary":
        status = "boundary"

    else:
        status = (
            "verified"
            if matches
            else "mismatch"
        )

    return {
        **replay,
        "status": status,
        "matches_current": matches,
        "replayed_hash": replayed_hash,
        "current_hash": current_hash,
        "replayed_row_count": len(
            replay_rows
        ),
        "current_row_count": len(
            current_rows
        ),
    }
