"""Canonical hashes used by SQL persistence."""

from __future__ import annotations

import hashlib
import json


def object_locator_payload(
    bucket: str,
    object_key: str,
    version_id: str,
) -> bytes:
    """Return the canonical UTF-8 representation of an S3 locator."""
    if not bucket:
        raise ValueError("bucket must not be empty")
    if not object_key:
        raise ValueError("object_key must not be empty")
    if not version_id:
        raise ValueError("version_id must not be empty")

    return json.dumps(
        [bucket, object_key, version_id],
        ensure_ascii=False,
        separators=(",", ":"),
    ).encode("utf-8")


def object_locator_hash(
    bucket: str,
    object_key: str,
    version_id: str,
) -> bytes:
    """Return the 32-byte SHA-256 locator stored in pricing.stored_object."""
    return hashlib.sha256(
        object_locator_payload(bucket, object_key, version_id)
    ).digest()


def validate_sha256_hex(value: str, *, field: str = "sha256") -> str:
    """Validate and normalize a hexadecimal SHA-256 string."""
    normalized = value.lower()

    if len(normalized) != 64:
        raise ValueError(f"{field} must contain exactly 64 hexadecimal characters")

    try:
        bytes.fromhex(normalized)
    except ValueError as exc:
        raise ValueError(f"{field} must be hexadecimal") from exc

    return normalized
