
"""
Physical persistence helpers for Tender Tool member-data lineage.

This module deliberately knows nothing about Qt.

Initial member data:
    Parquet, one file per unique source_dataset_id.

Sparse change events:
    Parquet, one file per quote_dataset_id.

Small provenance/index information:
    JSON-safe dictionaries stored by state_persistence.py.

Dynamically typed before/suggested/final values and structural metadata are
encoded as canonical JSON strings inside Parquet so type information survives
round-trip without widening every possible member field into separate columns.
"""

import io
import json

import polars as pl

from dataio.member_store import (
    rows_from_parquet_bytes,
    rows_to_parquet_bytes,
)
from rules.member_data import MemberRow
from core.member_lineage import (
    canonical_member_rows,
    hash_member_rows,
)


CHANGE_COLUMNS = [
    "event_id",
    "schema_version",
    "quote_dataset_id",
    "source_dataset_id",
    "sheet_name",
    "member_row_id",
    "field_name",
    "operation",
    "previous_value_json",
    "suggested_value_json",
    "final_value_json",
    "decision",
    "change_source",
    "suggestion_source",
    "rule_version",
    "model_version",
    "confidence",
    "changed_at",
    "metadata_json",
]


def _json_dump(value):
    return json.dumps(
        value,
        ensure_ascii=False,
        sort_keys=True,
        separators=(",", ":"),
        allow_nan=False,
    )


def _json_load(value):
    if value in (None, ""):
        return None

    return json.loads(value)


def initial_records_to_parquet_bytes(records):
    """
    Stored canonical Initial records -> MemberRow Parquet bytes.
    """
    rows = []

    for record in records or []:
        if not isinstance(record, dict):
            raise ValueError(
                "Initial snapshot rows must be dictionaries."
            )

        rows.append(
            MemberRow(**record)
        )

    return rows_to_parquet_bytes(rows)


def initial_records_from_parquet_bytes(data):
    """
    Initial Parquet bytes -> canonical row dictionaries.
    """
    rows = rows_from_parquet_bytes(data)

    return canonical_member_rows(rows)


def initial_hash_from_parquet_bytes(data):
    rows = rows_from_parquet_bytes(data)

    return hash_member_rows(rows)


def changes_to_parquet_bytes(events):
    """
    Encode heterogeneous sparse events into a stable Parquet schema.
    """
    records = []

    for event in events or []:
        if not isinstance(event, dict):
            raise ValueError(
                "Change events must be dictionaries."
            )

        records.append({
            "event_id": str(
                event.get("event_id") or ""
            ),
            "schema_version": int(
                event.get("schema_version") or 1
            ),
            "quote_dataset_id": str(
                event.get("quote_dataset_id") or ""
            ),
            "source_dataset_id": str(
                event.get("source_dataset_id") or ""
            ),
            "sheet_name": (
                None
                if event.get("sheet_name") is None
                else str(event.get("sheet_name"))
            ),
            "member_row_id": (
                None
                if event.get("member_row_id") is None
                else str(event.get("member_row_id"))
            ),
            "field_name": (
                None
                if event.get("field_name") is None
                else str(event.get("field_name"))
            ),
            "operation": str(
                event.get("operation") or ""
            ),
            "previous_value_json": _json_dump(
                event.get("previous_value")
            ),
            "suggested_value_json": _json_dump(
                event.get("suggested_value")
            ),
            "final_value_json": _json_dump(
                event.get("final_value")
            ),
            "decision": (
                None
                if event.get("decision") is None
                else str(event.get("decision"))
            ),
            "change_source": str(
                event.get("change_source") or ""
            ),
            "suggestion_source": (
                None
                if event.get("suggestion_source") is None
                else str(event.get("suggestion_source"))
            ),
            "rule_version": (
                None
                if event.get("rule_version") is None
                else str(event.get("rule_version"))
            ),
            "model_version": (
                None
                if event.get("model_version") is None
                else str(event.get("model_version"))
            ),
            "confidence": (
                None
                if event.get("confidence") is None
                else float(event.get("confidence"))
            ),
            "changed_at": str(
                event.get("changed_at") or ""
            ),
            "metadata_json": _json_dump(
                event.get("metadata") or {}
            ),
        })

    schema = {
        "event_id": pl.Utf8,
        "schema_version": pl.Int64,
        "quote_dataset_id": pl.Utf8,
        "source_dataset_id": pl.Utf8,
        "sheet_name": pl.Utf8,
        "member_row_id": pl.Utf8,
        "field_name": pl.Utf8,
        "operation": pl.Utf8,
        "previous_value_json": pl.Utf8,
        "suggested_value_json": pl.Utf8,
        "final_value_json": pl.Utf8,
        "decision": pl.Utf8,
        "change_source": pl.Utf8,
        "suggestion_source": pl.Utf8,
        "rule_version": pl.Utf8,
        "model_version": pl.Utf8,
        "confidence": pl.Float64,
        "changed_at": pl.Utf8,
        "metadata_json": pl.Utf8,
    }

    if records:
        frame = pl.DataFrame(
            records,
            schema=schema,
        )
    else:
        frame = pl.DataFrame(
            schema=schema,
        )

    buf = io.BytesIO()
    frame.write_parquet(buf)

    return buf.getvalue()


def changes_from_parquet_bytes(data):
    frame = pl.read_parquet(
        io.BytesIO(data)
    )

    missing = [
        name
        for name in CHANGE_COLUMNS
        if name not in frame.columns
    ]

    if missing:
        raise ValueError(
            "Lineage change parquet is missing columns: "
            + ", ".join(missing)
        )

    out = []

    for record in frame.iter_rows(named=True):

        out.append({
            "event_id": record["event_id"],
            "schema_version": record["schema_version"],
            "quote_dataset_id": record["quote_dataset_id"],
            "source_dataset_id": record["source_dataset_id"],
            "sheet_name": record["sheet_name"],
            "member_row_id": record["member_row_id"],
            "field_name": record["field_name"],
            "operation": record["operation"],
            "previous_value": _json_load(
                record["previous_value_json"]
            ),
            "suggested_value": _json_load(
                record["suggested_value_json"]
            ),
            "final_value": _json_load(
                record["final_value_json"]
            ),
            "decision": record["decision"],
            "change_source": record["change_source"],
            "suggestion_source": record["suggestion_source"],
            "rule_version": record["rule_version"],
            "model_version": record["model_version"],
            "confidence": record["confidence"],
            "changed_at": record["changed_at"],
            "metadata": (
                _json_load(record["metadata_json"])
                or {}
            ),
        })

    return out
