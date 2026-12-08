from __future__ import annotations

import json
from types import SimpleNamespace
from unittest.mock import Mock

import polars as pl
import pytest

from BackendEngine.pricing_engine.persistence import manifest
from BackendEngine.pricing_engine.persistence.runs import (
    RunVersions,
)


UUID_1 = "00000000-0000-0000-0000-000000000001"
UUID_2 = "00000000-0000-0000-0000-000000000002"
UUID_3 = "00000000-0000-0000-0000-000000000003"


class _Connection:
    def __init__(self, cursor):
        self._cursor = cursor

    def cursor(self):
        return self._cursor


class _Transaction:
    def __init__(self, connection):
        self.connection = connection

    def __enter__(self):
        return self.connection

    def __exit__(
        self,
        exc_type,
        exc_value,
        traceback,
    ):
        return False


def _payload():
    return {
        "schema_version": "1.0",
        "quotes": {
            "quote.ctr": {
                "identity": {
                    "scheme_business_key":
                        "SCHEME-001",
                    "scheme_name":
                        "Test Scheme",
                    "quote_sequence": 1,
                    "quote_type_code":
                        "New Business",
                    "quote_group_code":
                        "GAP Core",
                    "tender_number":
                        "TENDER-001",
                    "external_quote_number":
                        "QUOTE-001",
                },
                "versions": {
                    "git_commit_hash":
                        "a" * 40,
                    "image_tag":
                        "unit-test",
                    "basis_version_code":
                        "basis-test",
                    "assumption_version_code":
                        "assumption-test",
                },
                "source_objects": {
                    "gla_sheet": {
                        "bucket":
                            "test-input",
                        "object_key":
                            "quote/gla.parquet",
                        "version_id":
                            "v1",
                        "zone":
                            "INPUT",
                        "object_type_code":
                            "MEMBER_SOURCE",
                        "content_type":
                            "application/x-parquet",
                        "size_bytes":
                            100,
                        "sha256":
                            "b" * 64,
                        "original_name":
                            "gla.parquet",
                    },
                },
                "workbench_version":
                    "unit-test",
            },
        },
    }


def _write(tmp_path, payload):
    path = tmp_path / "manifest.json"
    path.write_text(
        json.dumps(payload),
        encoding="utf-8",
    )
    return path


def test_load_manifest_parses_identity_versions_and_sources(
    tmp_path,
):
    parsed = manifest.load_persistence_manifest(
        _write(
            tmp_path,
            _payload(),
        )
    )

    quote = parsed.quote_for_path(
        "somewhere/quote.ctr"
    )

    assert (
        quote.identity.scheme_business_key
        == "SCHEME-001"
    )
    assert (
        quote.versions.git_commit_hash
        == "a" * 40
    )
    assert (
        quote.versions.basis_version_code
        == "basis-test"
    )
    assert set(quote.source_objects) == {
        "gla_sheet"
    }
    assert (
        quote.source_objects[
            "gla_sheet"
        ].sha256
        == "b" * 64
    )


def test_manifest_rejects_unknown_fields(
    tmp_path,
):
    payload = _payload()
    payload["secret"] = "not-allowed"

    with pytest.raises(
        ValueError,
        match="Unknown manifest fields: secret",
    ):
        manifest.load_persistence_manifest(
            _write(
                tmp_path,
                payload,
            )
        )


def test_manifest_rejects_connection_string(
    tmp_path,
):
    payload = _payload()
    payload["quotes"]["quote.ctr"][
        "connection_string"
    ] = "secret"

    with pytest.raises(
        ValueError,
        match=(
            "Unknown quote fields: "
            "connection_string"
        ),
    ):
        manifest.load_persistence_manifest(
            _write(
                tmp_path,
                payload,
            )
        )


def test_manifest_rejects_invalid_git_commit(
    tmp_path,
):
    payload = _payload()
    payload["quotes"]["quote.ctr"][
        "versions"
    ]["git_commit_hash"] = "not-a-commit"

    with pytest.raises(
        ValueError,
        match=(
            "git_commit_hash must be a "
            "40-character hexadecimal Git commit"
        ),
    ):
        manifest.load_persistence_manifest(
            _write(
                tmp_path,
                payload,
            )
        )


def test_manifest_requires_genuine_case_identifier(
    tmp_path,
):
    payload = _payload()
    identity = payload[
        "quotes"
    ]["quote.ctr"]["identity"]

    identity.pop("tender_number")

    with pytest.raises(
        ValueError,
        match=(
            "At least one genuine case business "
            "identifier is required"
        ),
    ):
        manifest.load_persistence_manifest(
            _write(
                tmp_path,
                payload,
            )
        )


def test_required_roles_follow_priced_results():
    ctr = SimpleNamespace(
        scheme=SimpleNamespace(
            spouse_use_sp_sheet=True
        )
    )

    all_results = {
        "gla": pl.DataFrame(
            {
                "member_no": [1],
            }
        ),
        "spouse_gla": pl.DataFrame(
            {
                "member_no": [1],
            }
        ),
        "ext_fc": pl.DataFrame(
            {
                "relative_type": [
                    "parent"
                ],
            }
        ),
    }

    assert manifest.required_member_roles(
        ctr,
        all_results,
    ) == (
        "gla_sheet",
        "sp_sheet",
    )


def test_required_source_validation_rejects_missing_role():
    ctr = SimpleNamespace(
        scheme=SimpleNamespace(
            spouse_use_sp_sheet=True
        )
    )

    all_results = {
        "gla": pl.DataFrame(
            {
                "member_no": [1],
            }
        ),
        "spouse_gla": pl.DataFrame(
            {
                "member_no": [1],
            }
        ),
    }

    source = _payload()[
        "quotes"
    ]["quote.ctr"]["source_objects"][
        "gla_sheet"
    ]

    stored = manifest._parse_source_object(
        source,
        "gla_sheet",
    )

    with pytest.raises(
        ValueError,
        match=(
            "missing required member source roles: "
            "sp_sheet"
        ),
    ):
        manifest.validate_required_source_objects(
            ctr=ctr,
            all_results=all_results,
            source_objects={
                "gla_sheet": stored,
            },
        )


def test_resolve_plan_uses_registered_version_keys(
    tmp_path,
    monkeypatch,
):
    parsed = manifest.load_persistence_manifest(
        _write(
            tmp_path,
            _payload(),
        )
    )
    quote = parsed.quote_for_path(
        "quote.ctr"
    )

    cursor = SimpleNamespace()
    connection = _Connection(cursor)

    monkeypatch.setattr(
        manifest,
        "connect_transaction",
        lambda value: _Transaction(
            connection
        ),
    )

    resolved = RunVersions(
        engine_version_id=UUID_1,
        basis_version_id=UUID_2,
        assumption_version_id=UUID_3,
    )

    resolver = Mock(
        return_value=resolved
    )

    monkeypatch.setattr(
        manifest,
        "resolve_run_versions",
        resolver,
    )

    ctr = SimpleNamespace(
        scheme=SimpleNamespace(
            spouse_use_sp_sheet=False
        )
    )

    all_results = {
        "gla": pl.DataFrame(
            {
                "member_no": [1],
            }
        ),
    }

    plan = manifest.resolve_persistence_plan(
        "connection",
        quote=quote,
        ctr=ctr,
        all_results=all_results,
    )

    resolver.assert_called_once_with(
        cursor,
        git_commit_hash="a" * 40,
        image_tag="unit-test",
        basis_version_code="basis-test",
        assumption_version_code=(
            "assumption-test"
        ),
    )

    assert plan.versions is resolved
    assert plan.identity is quote.identity
    assert (
        plan.source_objects
        is quote.source_objects
    )
    assert (
        plan.workbench_version
        == "unit-test"
    )
