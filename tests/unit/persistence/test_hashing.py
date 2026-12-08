from __future__ import annotations

import hashlib
import json

import pytest

from BackendEngine.pricing_engine.persistence.hashing import (
    object_locator_hash,
    object_locator_payload,
    validate_sha256_hex,
)


def test_locator_contract_matches_database_behavioral_gate():
    payload = object_locator_payload("ab", "c", "v1")

    assert payload == json.dumps(
        ["ab", "c", "v1"],
        ensure_ascii=False,
        separators=(",", ":"),
    ).encode("utf-8")

    assert object_locator_hash("ab", "c", "v1") == hashlib.sha256(payload).digest()


def test_locator_boundary_is_unambiguous():
    assert object_locator_hash("ab", "c", "v1") != object_locator_hash(
        "a", "bc", "v1"
    )


@pytest.mark.parametrize(
    "args",
    [
        ("", "key", "v1"),
        ("bucket", "", "v1"),
        ("bucket", "key", ""),
    ],
)
def test_locator_rejects_empty_components(args):
    with pytest.raises(ValueError):
        object_locator_hash(*args)


def test_sha256_validation_normalizes_case():
    raw = "A" * 64
    assert validate_sha256_hex(raw) == "a" * 64


@pytest.mark.parametrize("value", ["", "a" * 63, "a" * 65, "z" * 64])
def test_sha256_validation_rejects_invalid_values(value):
    with pytest.raises(ValueError):
        validate_sha256_hex(value)
