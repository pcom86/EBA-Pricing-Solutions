"""Immutable object registry persistence."""

from __future__ import annotations

from dataclasses import dataclass
from uuid import UUID, uuid4

from .hashing import object_locator_hash, validate_sha256_hex


@dataclass(frozen=True, slots=True)
class StoredObject:
    bucket: str
    object_key: str
    version_id: str
    zone: str
    object_type_code: str
    size_bytes: int
    sha256: str
    content_type: str | None = None
    original_name: str | None = None
    created_by: UUID | str | None = None

    def __post_init__(self) -> None:
        if self.size_bytes < 0:
            raise ValueError("size_bytes must be >= 0")

        validate_sha256_hex(self.sha256)

        if self.zone not in {
            "LANDING",
            "QUARANTINE",
            "REFERENCE",
            "INPUT",
            "RUN",
            "OUTPUT",
        }:
            raise ValueError(f"Unsupported object zone: {self.zone}")


def register_stored_object(cursor, item: StoredObject) -> str:
    """Return the existing object ID or insert the immutable locator once."""
    locator = object_locator_hash(
        item.bucket,
        item.object_key,
        item.version_id,
    )

    row = cursor.execute(
        """
        SELECT object_id, sha256
        FROM pricing.stored_object
        WHERE object_locator_hash = ?
        """,
        locator,
    ).fetchone()

    normalized_sha256 = validate_sha256_hex(item.sha256)

    if row is not None:
        if row.sha256.lower() != normalized_sha256:
            raise ValueError(
                "Stored object locator already exists with different content hash"
            )

        # SQL Server / pyodbc may surface UNIQUEIDENTIFIER text using
        # uppercase characters. Round-trip through UUID so persistence
        # APIs always return the canonical lowercase Python representation.
        return str(UUID(str(row.object_id)))

    object_id = str(uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.stored_object (
            object_id,
            bucket,
            object_key,
            version_id,
            object_locator_hash,
            zone,
            object_type_code,
            content_type,
            size_bytes,
            sha256,
            original_name,
            created_by
        )
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
        """,
        object_id,
        item.bucket,
        item.object_key,
        item.version_id,
        locator,
        item.zone,
        item.object_type_code,
        item.content_type,
        item.size_bytes,
        normalized_sha256,
        item.original_name,
        None if item.created_by is None else str(item.created_by),
    )

    return object_id
