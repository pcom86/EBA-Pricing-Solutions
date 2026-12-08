"""
Member-data lineage identity and metadata helpers.

This module contains no Qt dependencies and does not implement cleaning,
validation, pricing, CTR export, or persistence packaging.

Stage 1 responsibilities:
    * stable logical identity for substantive member rows;
    * quote-level lineage branch metadata;
    * source-dataset provenance;
    * helpers that do not assign identities to blank UI padding rows.

Historical member fields such as member_id, name and date of birth are not
used as lineage keys because those values are editable.
"""

from __future__ import annotations

from copy import deepcopy
from dataclasses import fields as dataclass_fields
from datetime import datetime, timezone
from hashlib import sha256
import json
from typing import Iterable, Optional
from uuid import uuid4


LINEAGE_SCHEMA_VERSION = 1

ROW_ORIGIN_CSV_IMPORT = "csv_import"
ROW_ORIGIN_CLIPBOARD_PASTE = "clipboard_paste"
ROW_ORIGIN_MANUAL_ENTRY = "manual_entry"
ROW_ORIGIN_QUOTE_COPY = "quote_copy"
ROW_ORIGIN_MASTER_DERIVED = "master_derived"
ROW_ORIGIN_LEGACY_BASELINE = "legacy_baseline"

VALID_ROW_ORIGINS = {
    ROW_ORIGIN_CSV_IMPORT,
    ROW_ORIGIN_CLIPBOARD_PASTE,
    ROW_ORIGIN_MANUAL_ENTRY,
    ROW_ORIGIN_QUOTE_COPY,
    ROW_ORIGIN_MASTER_DERIVED,
    ROW_ORIGIN_LEGACY_BASELINE,
}


def new_id(prefix: str) -> str:
    """Return an opaque stable identifier suitable for persisted lineage."""
    clean = str(prefix or "id").strip().lower().replace(" ", "_")
    return f"{clean}_{uuid4().hex}"


def utc_now_text() -> str:
    """Return a timezone-aware ISO-8601 UTC timestamp."""
    return datetime.now(timezone.utc).isoformat(timespec="seconds")


def new_source_dataset_id() -> str:
    return new_id("dataset")


def new_quote_dataset_id() -> str:
    return new_id("quote_dataset")


def new_member_row_id() -> str:
    return new_id("member_row")


def new_event_id() -> str:
    return new_id("event")


def substantive_row(row) -> bool:
    """
    True when a row represents actual member data.

    Blank MemberRow instances are used by the UI as display padding and
    deliberately remain without permanent identity.
    """
    if row is None:
        return False

    is_blank = getattr(row, "is_blank", None)

    if callable(is_blank):
        return not bool(is_blank())

    return True


def ensure_member_identity(
    row,
    *,
    row_origin: str,
    source_row_number: Optional[int] = None,
    parent_member_row_id: Optional[str] = None,
) -> Optional[str]:
    """
    Ensure a substantive row has a stable member_row_id.

    Existing identities are preserved. Blank UI padding rows are not
    allocated identities.
    """
    if not substantive_row(row):
        return None

    if row_origin not in VALID_ROW_ORIGINS:
        raise ValueError(f"Unsupported member row origin: {row_origin!r}")

    existing = str(getattr(row, "member_row_id", "") or "").strip()

    if not existing:
        row.member_row_id = new_member_row_id()

    if not str(getattr(row, "row_origin", "") or "").strip():
        row.row_origin = row_origin

    if (
        source_row_number is not None
        and getattr(row, "source_row_number", None) is None
    ):
        if isinstance(source_row_number, bool):
            raise TypeError("source_row_number must be an integer or None")

        row.source_row_number = int(source_row_number)

    if (
        parent_member_row_id
        and not str(
            getattr(row, "parent_member_row_id", "") or ""
        ).strip()
    ):
        row.parent_member_row_id = str(parent_member_row_id)

    return row.member_row_id


def ensure_member_identities(
    rows: Iterable,
    *,
    row_origin: str,
    source_row_start: Optional[int] = None,
) -> int:
    """
    Allocate identities to substantive rows only.

    Returns the number of newly identified rows.
    """
    allocated = 0

    for index, row in enumerate(rows):
        before = str(getattr(row, "member_row_id", "") or "").strip()

        source_number = (
            source_row_start + index
            if source_row_start is not None
            else None
        )

        result = ensure_member_identity(
            row,
            row_origin=row_origin,
            source_row_number=source_number,
        )

        after = str(getattr(row, "member_row_id", "") or "").strip()

        if result and not before and after:
            allocated += 1

    return allocated


def new_quote_lineage(
    *,
    source_dataset_id: Optional[str] = None,
    quote_dataset_id: Optional[str] = None,
    derived_from_dataset_id: Optional[str] = None,
    lineage_status: str = "active",
) -> dict:
    """
    Create JSON-safe quote-level lineage metadata.

    Detailed Initial snapshots and change events are introduced by later
    implementation stages.
    """
    return {
        "schema_version": LINEAGE_SCHEMA_VERSION,
        "source_dataset_id": (
            source_dataset_id or new_source_dataset_id()
        ),
        "quote_dataset_id": (
            quote_dataset_id or new_quote_dataset_id()
        ),
        "derived_from_dataset_id": derived_from_dataset_id,
        "lineage_status": str(lineage_status),
        "created_at": utc_now_text(),
        "initial_snapshot": None,
        "changes": [],
        "final_snapshot": None,
    }


def _canonical_value(value):
    """
    Convert supported member values into a deterministic JSON-safe form.

    This is intentionally simple because current persisted MemberRow fields are
    strings, numbers, None and the transient computed dict. The computed field
    is excluded from lineage hashing.
    """
    if value is None:
        return None

    if isinstance(value, bool):
        return bool(value)

    if isinstance(value, int):
        return int(value)

    if isinstance(value, float):
        if value != value:
            return None
        return float(value)

    if isinstance(value, str):
        return value

    if isinstance(value, dict):
        return {
            str(k): _canonical_value(v)
            for k, v in sorted(
                value.items(),
                key=lambda item: str(item[0]),
            )
        }

    if isinstance(value, (list, tuple)):
        return [
            _canonical_value(v)
            for v in value
        ]

    return str(value)


def member_row_record(row) -> dict:
    """
    Canonical persisted representation of one MemberRow for lineage.

    `computed` is intentionally excluded because it is transient and already
    excluded by dataio.member_store.
    """
    out = {}

    for field in dataclass_fields(row):
        name = field.name

        if name == "computed":
            continue

        out[name] = _canonical_value(
            getattr(row, name, None)
        )

    return out


def canonical_member_rows(rows) -> list:
    """
    Return substantive member rows in current row order as canonical dicts.

    Blank UI padding rows are not part of the member dataset.
    """
    return [
        member_row_record(row)
        for row in rows
        if substantive_row(row)
    ]


def _sha256_json(payload) -> str:
    """SHA-256 of `payload` as canonical JSON (sorted keys, compact separators, UTF-8, NaN
    rejected). This exact encoding is part of every stored Initial / Final hash - never change it."""
    encoded = json.dumps(
        payload,
        ensure_ascii=False,
        sort_keys=True,
        separators=(",", ":"),
        allow_nan=False,
    ).encode("utf-8")
    return sha256(encoded).hexdigest()


def hash_member_rows(rows) -> str:
    """
    SHA-256 of the canonical substantive member dataset.

    Row order is significant because the imported member population has an
    ordered source representation.
    """
    return _sha256_json(canonical_member_rows(rows))


def capture_initial_snapshot(
    quote,
    rows,
    *,
    source_name=None,
    source_type="csv",
) -> dict:
    """
    Capture the immutable Initial Member Data for this quote lineage.

    The snapshot is a deep-copied canonical record list, not references to the
    editable MemberRow objects.

    A second capture is refused. Re-import/replacement semantics will be
    designed separately rather than silently rewriting historical Initial.
    """
    lineage = ensure_quote_lineage(quote)

    if lineage.get("initial_snapshot") is not None:
        raise ValueError(
            "Initial Member Data has already been captured for this "
            "quote lineage."
        )

    records = canonical_member_rows(rows)

    initial_hash = hash_member_rows(rows)

    snapshot = {
        "source_dataset_id": lineage["source_dataset_id"],
        "source_name": (
            None if source_name is None else str(source_name)
        ),
        "source_type": str(source_type or ""),
        "imported_at": utc_now_text(),
        "initial_row_count": len(records),
        "initial_hash": initial_hash,
        "rows": deepcopy(records),
    }

    lineage["initial_snapshot"] = snapshot

    return snapshot


def verify_initial_snapshot(quote) -> bool:
    """
    Verify the stored Initial snapshot against its stored hash.

    This checks the immutable snapshot itself, not the current working member
    rows, which are allowed to diverge after cleaning/editing.
    """
    lineage = ensure_quote_lineage(quote)
    snapshot = lineage.get("initial_snapshot")

    if snapshot is None:
        return False

    records = snapshot.get("rows")

    if not isinstance(records, list):
        return False

    encoded = json.dumps(
        records,
        ensure_ascii=False,
        sort_keys=True,
        separators=(",", ":"),
        allow_nan=False,
    ).encode("utf-8")

    actual = sha256(encoded).hexdigest()

    return actual == snapshot.get("initial_hash")


def initial_snapshot_rows(quote) -> list:
    """
    Return a defensive deep copy of Initial records.

    Callers cannot mutate the stored snapshot through the returned object.
    """
    lineage = ensure_quote_lineage(quote)
    snapshot = lineage.get("initial_snapshot")

    if snapshot is None:
        return []

    return deepcopy(snapshot.get("rows") or [])



OPERATION_CELL_CHANGE = "cell_change"
OPERATION_SUGGESTION_DECISION = "suggestion_decision"

OPERATION_ROW_ADDED = "row_added"
OPERATION_ROW_REMOVED = "row_removed"
OPERATION_DUPLICATE_ROW_REMOVED = "duplicate_row_removed"
OPERATION_SHEET_CLEARED = "sheet_cleared"
OPERATION_SHEET_IMPORTED = "sheet_imported"
OPERATION_SHEET_DERIVED = "sheet_derived"
OPERATION_MEMBER_BOOK_COPIED = "member_book_copied"

DECISION_MANUAL_CHANGE = "manual_change"
DECISION_CELL_CLEARED = "cell_cleared"
DECISION_ACCEPTED = "accepted"
DECISION_REJECTED = "rejected"
DECISION_EDITED = "edited"

CHANGE_SOURCE_MANUAL_EDIT = "manual_edit"
CHANGE_SOURCE_CLIPBOARD_PASTE = "clipboard_paste"
CHANGE_SOURCE_SUGGESTED_FIX = "suggested_fix"


def _normalise_event_value(value):
    """
    Return a deterministic JSON-safe event value.

    Event values describe persisted field values. Transient objects and Qt
    values are not stored.
    """
    return _canonical_value(value)


# Event payload keys between the identity header and the trailer, in STORED order. Every event
# - cell change, suggestion decision or structural - has exactly these keys; the dict's key
# order is part of the persisted format, so build events only through _new_event().
_EVENT_PAYLOAD_KEYS = (
    "sheet_name",
    "member_row_id",
    "field_name",
    "operation",
    "previous_value",
    "suggested_value",
    "final_value",
    "decision",
    "change_source",
    "suggestion_source",
    "rule_version",
    "model_version",
    "confidence",
)

_CHANGE_EVENT_IDENTITY_ERRORS = (
    "A stable member_row_id is required for a change event.",
    "field_name is required for a cell change event.",
    "sheet_name is required for a change event.",
)

_SUGGESTION_IDENTITY_ERRORS = (
    "A stable member_row_id is required for a suggestion decision.",
    "field_name is required for a suggestion decision.",
    "sheet_name is required for a suggestion decision.",
)


def _optional_str(value):
    return None if value is None else str(value)


def _optional_float(value):
    return None if value is None else float(value)


def _cell_identity(member_row_id, field_name, sheet_name, errors):
    """(row_id, field, sheet) stripped. Raises ValueError with errors[i] for the first blank
    one, checked in the order row id, field, sheet."""
    identity = (
        str(member_row_id or "").strip(),
        str(field_name or "").strip(),
        str(sheet_name or "").strip(),
    )
    for value, message in zip(identity, errors):
        if not value:
            raise ValueError(message)
    return identity


def _new_event(lineage, payload, metadata):
    """One lineage event dict: identity header, `payload` (every key of _EVENT_PAYLOAD_KEYS),
    then timestamp and metadata - in the stored key order."""
    event = {
        "event_id": new_event_id(),
        "schema_version": LINEAGE_SCHEMA_VERSION,
        "quote_dataset_id": lineage["quote_dataset_id"],
        "source_dataset_id": lineage["source_dataset_id"],
    }
    for key in _EVENT_PAYLOAD_KEYS:
        event[key] = payload[key]
    event["changed_at"] = utc_now_text()
    event["metadata"] = metadata
    return event


def _append_event(lineage, event):
    """Append to the quote's stream; return an independent copy for the caller."""
    lineage.setdefault("changes", []).append(event)
    return deepcopy(event)


def append_change_event(
    quote,
    *,
    sheet_name,
    member_row_id,
    field_name,
    previous_value,
    final_value,
    operation=OPERATION_CELL_CHANGE,
    decision=DECISION_MANUAL_CHANGE,
    change_source=CHANGE_SOURCE_MANUAL_EDIT,
    suggested_value=None,
    suggestion_source=None,
    rule_version=None,
    model_version=None,
    confidence=None,
    event_metadata=None,
):
    """
    Append one sparse lineage event.

    Identical before/after values produce no event.

    This Stage 4 function is intentionally limited to already-committed,
    stable-row cell changes. Row-level and suggestion-decision semantics are
    introduced separately in later stages.
    """
    lineage = ensure_quote_lineage(quote)
    row_id, field, sheet = _cell_identity(member_row_id, field_name, sheet_name,
                                          _CHANGE_EVENT_IDENTITY_ERRORS)
    before = _normalise_event_value(previous_value)
    after = _normalise_event_value(final_value)
    if before == after:
        return None
    payload = {
        "sheet_name": sheet,
        "member_row_id": row_id,
        "field_name": field,
        "operation": str(operation),
        "previous_value": before,
        "suggested_value": _normalise_event_value(suggested_value),
        "final_value": after,
        "decision": str(decision),
        "change_source": str(change_source),
        "suggestion_source": _optional_str(suggestion_source),
        "rule_version": _optional_str(rule_version),
        "model_version": _optional_str(model_version),
        "confidence": _optional_float(confidence),
    }
    return _append_event(lineage, _new_event(lineage, payload, deepcopy(event_metadata or {})))


STRUCTURAL_OPERATIONS = {
    OPERATION_ROW_ADDED,
    OPERATION_ROW_REMOVED,
    OPERATION_DUPLICATE_ROW_REMOVED,
    OPERATION_SHEET_CLEARED,
    OPERATION_SHEET_IMPORTED,
    OPERATION_SHEET_DERIVED,
    OPERATION_MEMBER_BOOK_COPIED,
}


def _unique_row_ids(values):
    """Stripped, non-blank row ids in first-seen order without duplicates."""
    ids = []
    for value in values or []:
        value = str(value or "").strip()
        if value and value not in ids:
            ids.append(value)
    return ids


def append_structural_event(
    quote,
    *,
    operation,
    sheet_name=None,
    member_row_id=None,
    row_origin=None,
    source_sheet=None,
    source_quote_dataset_id=None,
    affected_member_row_ids=None,
    metadata=None,
):
    """
    Append one structural lineage event.

    Structural events explain changes that cannot be represented correctly as
    ordinary cell edits, such as deleting a row, replacing a sheet, deriving a
    product sheet, or copying an entire member book.

    They intentionally do not fabricate per-cell changes.
    """
    if operation not in STRUCTURAL_OPERATIONS:
        raise ValueError(
            f"Unsupported structural operation: {operation!r}"
        )
    lineage = ensure_quote_lineage(quote)
    ids = _unique_row_ids(affected_member_row_ids)
    row_id = str(member_row_id or "").strip() or None
    if row_id and row_id not in ids:
        ids.append(row_id)
    payload = {
        "sheet_name": _optional_str(sheet_name),
        "member_row_id": row_id,
        "field_name": None,
        "operation": operation,
        "previous_value": None,
        "suggested_value": None,
        "final_value": None,
        "decision": None,
        "change_source": "structural",
        "suggestion_source": None,
        "rule_version": None,
        "model_version": None,
        "confidence": None,
    }
    event_metadata = {
        "row_origin": _optional_str(row_origin),
        "source_sheet": _optional_str(source_sheet),
        "source_quote_dataset_id": _optional_str(source_quote_dataset_id),
        "affected_member_row_ids": ids,
        **deepcopy(metadata or {}),
    }
    return _append_event(lineage, _new_event(lineage, payload, event_metadata))



_SUGGESTION_DECISIONS = frozenset({
    DECISION_ACCEPTED,
    DECISION_REJECTED,
    DECISION_EDITED,
})


def append_suggestion_decision_event(
    quote,
    *,
    sheet_name,
    member_row_id,
    field_name,
    current_value,
    suggested_value,
    final_value,
    decision,
    suggestion_source,
    rule_version=None,
    reason=None,
    model_version=None,
    confidence=None,
):
    """
    Append an explicit accepted/rejected/edited suggestion decision.

    Rejected suggestions are deliberately recorded even when:
        current_value == final_value

    That is why this function does not use cell-change no-op suppression.
    The decision is validated BEFORE the quote's lineage is touched.
    """
    if decision not in _SUGGESTION_DECISIONS:
        raise ValueError(
            f"Unsupported suggestion decision: {decision!r}"
        )
    lineage = ensure_quote_lineage(quote)
    row_id, field, sheet = _cell_identity(member_row_id, field_name, sheet_name,
                                          _SUGGESTION_IDENTITY_ERRORS)
    payload = {
        "sheet_name": sheet,
        "member_row_id": row_id,
        "field_name": field,
        "operation": OPERATION_SUGGESTION_DECISION,
        "previous_value": _normalise_event_value(current_value),
        "suggested_value": _normalise_event_value(suggested_value),
        "final_value": _normalise_event_value(final_value),
        "decision": decision,
        "change_source": CHANGE_SOURCE_SUGGESTED_FIX,
        "suggestion_source": _optional_str(suggestion_source),
        "rule_version": _optional_str(rule_version),
        "model_version": _optional_str(model_version),
        "confidence": _optional_float(confidence),
    }
    return _append_event(lineage, _new_event(lineage, payload, {"reason": _optional_str(reason)}))



def change_events(quote) -> list:
    """
    Return a defensive copy of the append-only event stream.
    """
    lineage = ensure_quote_lineage(quote)

    return deepcopy(lineage.get("changes") or [])


def change_event_count(quote) -> int:
    lineage = ensure_quote_lineage(quote)

    return len(lineage.get("changes") or [])



def _stripped(value):
    return str(value or "").strip()


def _cell_event_ok(event, metadata, sheet, row_id, field):
    """Cell change / suggestion decision: a concrete cell identity."""
    return bool(sheet and row_id and field)


def _row_event_ok(event, metadata, sheet, row_id, field):
    """Row structural event: sheet + stable member identity, no field."""
    return bool(sheet and row_id) and event.get("field_name") in (None, "")


def _sheet_event_ok(event, metadata, sheet, row_id, field):
    """Sheet structural event: sheet, no field, a clean unique list of affected row ids, and a
    source sheet when the sheet was derived."""
    if not sheet or event.get("field_name") not in (None, ""):
        return False
    affected = metadata.get("affected_member_row_ids", [])
    if not isinstance(affected, list):
        return False
    if any(not str(value or "").strip() for value in affected):
        return False
    if len(set(affected)) != len(affected):
        return False
    return not (event.get("operation") == OPERATION_SHEET_DERIVED
                and not _stripped(metadata.get("source_sheet")))


def _book_copy_event_ok(event, metadata, sheet, row_id, field):
    """Member-book copy: whole quote, so no field or row - but the source quote dataset."""
    if event.get("field_name") not in (None, ""):
        return False
    if event.get("member_row_id") not in (None, ""):
        return False
    return bool(_stripped(metadata.get("source_quote_dataset_id")))


# (operations, shape check) - every allowed operation appears in exactly one group.
_EVENT_SHAPE_CHECKS = (
    (frozenset({OPERATION_CELL_CHANGE, OPERATION_SUGGESTION_DECISION}), _cell_event_ok),
    (frozenset({OPERATION_ROW_ADDED, OPERATION_ROW_REMOVED, OPERATION_DUPLICATE_ROW_REMOVED}), _row_event_ok),
    (frozenset({OPERATION_SHEET_CLEARED, OPERATION_SHEET_IMPORTED, OPERATION_SHEET_DERIVED}), _sheet_event_ok),
    (frozenset({OPERATION_MEMBER_BOOK_COPIED}), _book_copy_event_ok),
)
_ALLOWED_EVENT_OPERATIONS = frozenset().union(*(ops for ops, _check in _EVENT_SHAPE_CHECKS))
_EVENT_REQUIRED_KEYS = frozenset({
    "event_id",
    "quote_dataset_id",
    "source_dataset_id",
    "operation",
    "changed_at",
    "metadata",
})


def _event_envelope_ok(event, lineage, seen) -> bool:
    """Checks common to every event; records the event id in `seen`."""
    if not isinstance(event, dict) or not _EVENT_REQUIRED_KEYS.issubset(event):
        return False
    event_id = _stripped(event.get("event_id"))
    if not event_id or event_id in seen:
        return False
    seen.add(event_id)
    if event.get("quote_dataset_id") != lineage.get("quote_dataset_id"):
        return False
    if event.get("source_dataset_id") != lineage.get("source_dataset_id"):
        return False
    return event.get("operation") in _ALLOWED_EVENT_OPERATIONS and isinstance(event.get("metadata"), dict)


def verify_change_events(quote) -> bool:
    """
    Validate the append-only lineage stream using operation-specific rules.

    Cell and suggestion events require a concrete cell identity.

    Row structural events require a sheet and stable member identity.

    Sheet structural events require a sheet but may describe multiple rows
    through metadata["affected_member_row_ids"].

    A member-book copy applies to the whole quote and therefore does not
    require a sheet, row, or field.
    """
    lineage = ensure_quote_lineage(quote)
    events = lineage.get("changes")
    if not isinstance(events, list):
        return False
    seen = set()
    for event in events:
        if not _event_envelope_ok(event, lineage, seen):
            return False
        sheet = _stripped(event.get("sheet_name"))
        row_id = _stripped(event.get("member_row_id"))
        field = _stripped(event.get("field_name"))
        operation = event.get("operation")
        check = next(fn for ops, fn in _EVENT_SHAPE_CHECKS if operation in ops)
        if not check(event, event.get("metadata"), sheet, row_id, field):
            return False
    return True




def canonical_member_book(member_book) -> dict:
    """
    Return the complete operational member book in canonical form.

    Every known sheet remains represented, even when it contains zero
    substantive rows. Blank UI padding rows are excluded.

    Sheet names are sorted so dictionary insertion order cannot alter the
    member-book hash.
    """
    if not isinstance(member_book, dict):
        raise TypeError(
            "member_book must be a dictionary of sheet name to row list."
        )

    return {
        str(sheet_name): canonical_member_rows(
            member_book.get(sheet_name) or []
        )
        for sheet_name in sorted(
            member_book,
            key=lambda value: str(value),
        )
    }


def member_book_sheet_hashes(member_book) -> dict:
    """
    SHA-256 hash for each individual operational member sheet.
    """
    canonical = canonical_member_book(member_book)

    out = {}

    for sheet_name, records in canonical.items():
        encoded = json.dumps(
            records,
            ensure_ascii=False,
            sort_keys=True,
            separators=(",", ":"),
            allow_nan=False,
        ).encode("utf-8")

        out[sheet_name] = sha256(encoded).hexdigest()

    return out


def member_book_sheet_row_counts(member_book) -> dict:
    canonical = canonical_member_book(member_book)

    return {
        sheet_name: len(records)
        for sheet_name, records in canonical.items()
    }


def hash_member_book(member_book) -> str:
    """
    SHA-256 for the complete operational quote member book.

    The hash includes:
        * every sheet name;
        * every substantive row;
        * stable member identities;
        * row order within each sheet;
        * canonical field values.

    Transient MemberRow.computed values and blank UI padding are excluded.
    """
    return _sha256_json(canonical_member_book(member_book))


def capture_final_snapshot(
    quote,
    *,
    capture_reason="durable_save",
) -> dict:
    """
    Capture metadata for the complete current operational member book.

    No third full member-data copy is stored here. The current quote.members
    rows are the operational Final dataset. This snapshot records hashes and
    counts that verify those rows.
    """
    lineage = ensure_quote_lineage(quote)

    sheet_hashes = member_book_sheet_hashes(
        quote.members
    )

    row_counts = member_book_sheet_row_counts(
        quote.members
    )

    snapshot = {
        "quote_dataset_id": lineage["quote_dataset_id"],
        "source_dataset_id": lineage["source_dataset_id"],
        "captured_at": utc_now_text(),
        "capture_reason": str(capture_reason),
        "member_book_hash": hash_member_book(
            quote.members
        ),
        "sheet_hashes": sheet_hashes,
        "sheet_row_counts": row_counts,
        "total_row_count": sum(
            row_counts.values()
        ),
    }

    lineage["final_snapshot"] = snapshot

    return deepcopy(snapshot)


def verify_final_snapshot(quote) -> bool:
    """
    Verify Final metadata against the current operational member book.
    """
    lineage = ensure_quote_lineage(quote)
    snapshot = lineage.get("final_snapshot")

    if not isinstance(snapshot, dict):
        return False

    if (
        snapshot.get("quote_dataset_id")
        != lineage.get("quote_dataset_id")
    ):
        return False

    if (
        snapshot.get("source_dataset_id")
        != lineage.get("source_dataset_id")
    ):
        return False

    expected_hash = hash_member_book(
        quote.members
    )

    if (
        snapshot.get("member_book_hash")
        != expected_hash
    ):
        return False

    expected_sheet_hashes = (
        member_book_sheet_hashes(
            quote.members
        )
    )

    if (
        snapshot.get("sheet_hashes")
        != expected_sheet_hashes
    ):
        return False

    expected_counts = (
        member_book_sheet_row_counts(
            quote.members
        )
    )

    if (
        snapshot.get("sheet_row_counts")
        != expected_counts
    ):
        return False

    if (
        snapshot.get("total_row_count")
        != sum(expected_counts.values())
    ):
        return False

    return True



def ensure_quote_lineage(quote) -> dict:
    """
    Ensure a quote has minimally valid JSON-safe lineage metadata.
    """
    current = getattr(quote, "member_lineage", None)

    if not isinstance(current, dict):
        current = {}

    if not current.get("schema_version"):
        current["schema_version"] = LINEAGE_SCHEMA_VERSION

    if not current.get("source_dataset_id"):
        current["source_dataset_id"] = new_source_dataset_id()

    if not current.get("quote_dataset_id"):
        current["quote_dataset_id"] = new_quote_dataset_id()

    current.setdefault("derived_from_dataset_id", None)
    current.setdefault("lineage_status", "active")
    current.setdefault("created_at", utc_now_text())
    current.setdefault("initial_snapshot", None)
    current.setdefault("changes", [])
    current.setdefault("final_snapshot", None)

    quote.member_lineage = current
    return current


def branch_quote_lineage(source_lineage: Optional[dict]) -> dict:
    """
    Create a new quote lineage branch while retaining source provenance.
    """
    source = (
        dict(source_lineage)
        if isinstance(source_lineage, dict)
        else {}
    )

    source_dataset_id = (
        source.get("source_dataset_id")
        or new_source_dataset_id()
    )

    return new_quote_lineage(
        source_dataset_id=source_dataset_id,
        derived_from_dataset_id=source.get("quote_dataset_id"),
    )
