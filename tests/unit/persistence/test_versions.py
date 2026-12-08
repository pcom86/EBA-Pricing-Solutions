from __future__ import annotations

import hashlib
from pathlib import Path

import pytest

from BackendEngine.pricing_engine.persistence.versions import (
    build_snapshot_manifest,
)


def test_snapshot_manifest_is_path_order_independent(
    tmp_path,
):
    first = tmp_path / "snapshot"
    first.mkdir()

    (first / "b.parquet").write_bytes(
        b"second"
    )
    (first / "a.parquet").write_bytes(
        b"first"
    )

    before = build_snapshot_manifest(
        first
    )

    # Rewriting in another order does not alter canonical ordering.
    (first / "a.parquet").write_bytes(
        b"first"
    )
    (first / "b.parquet").write_bytes(
        b"second"
    )

    after = build_snapshot_manifest(
        first
    )

    assert before == after


def test_snapshot_manifest_excludes_derived_bundle(
    tmp_path,
):
    folder = tmp_path / "snapshot"
    folder.mkdir()

    (folder / "table.parquet").write_bytes(
        b"canonical"
    )

    before = build_snapshot_manifest(
        folder
    )

    (folder / "_snapshot_bundle.zip").write_bytes(
        b"derived packaging bytes"
    )

    after = build_snapshot_manifest(
        folder
    )

    assert before == after
    assert after.file_count == 1


def test_snapshot_manifest_changes_with_file_content(
    tmp_path,
):
    folder = tmp_path / "snapshot"
    folder.mkdir()

    path = folder / "table.parquet"
    path.write_bytes(b"first")

    first = build_snapshot_manifest(
        folder
    )

    path.write_bytes(b"second")

    second = build_snapshot_manifest(
        folder
    )

    assert (
        first.bundle_hash
        != second.bundle_hash
    )


def test_snapshot_manifest_includes_relative_path(
    tmp_path,
):
    folder = tmp_path / "snapshot"
    folder.mkdir()

    one = folder / "one"
    two = folder / "two"

    one.mkdir()
    two.mkdir()

    (one / "table.parquet").write_bytes(
        b"same"
    )
    (two / "table.parquet").write_bytes(
        b"same"
    )

    result = build_snapshot_manifest(
        folder
    )

    assert result.file_count == 2
    assert "one/table.parquet" in (
        result.manifest_text
    )
    assert "two/table.parquet" in (
        result.manifest_text
    )


def test_snapshot_manifest_rejects_empty_folder(
    tmp_path,
):
    folder = tmp_path / "empty"
    folder.mkdir()

    with pytest.raises(ValueError):
        build_snapshot_manifest(
            folder
        )
