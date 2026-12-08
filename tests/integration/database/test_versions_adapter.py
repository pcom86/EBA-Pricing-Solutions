from __future__ import annotations

import uuid

import pytest

from BackendEngine.pricing_engine.persistence.objects import (
    StoredObject,
    register_stored_object,
)
from BackendEngine.pricing_engine.persistence.versions import (
    SnapshotManifest,
    register_assumption_version,
    register_basis_version,
    register_engine_version,
    register_snapshot_manifest_object,
    resolve_run_versions,
)


pytestmark = pytest.mark.integration


def _manifest(version_code, digest):
    return SnapshotManifest(
        version_code=version_code,
        file_count=1,
        total_bytes=10,
        manifest_text=(
            f"table.parquet\t10\t{digest}"
        ),
        bundle_hash=digest,
    )


def test_engine_version_registration_is_idempotent(
    cur,
):
    commit = "a" * 40
    image_tag = (
        "integration-"
        + uuid.uuid4().hex
    )

    first = register_engine_version(
        cur,
        version_code="integration",
        git_commit_hash=commit,
        image_tag=image_tag,
        dependency_lock_hash="b" * 64,
    )

    second = register_engine_version(
        cur,
        version_code="integration",
        git_commit_hash=commit,
        image_tag=image_tag,
        dependency_lock_hash="b" * 64,
    )

    assert first == second


def test_engine_version_rejects_immutable_mismatch(
    cur,
):
    commit = "c" * 40
    image_tag = (
        "integration-"
        + uuid.uuid4().hex
    )

    register_engine_version(
        cur,
        version_code="one",
        git_commit_hash=commit,
        image_tag=image_tag,
    )

    with pytest.raises(
        ValueError,
        match="version_code",
    ):
        register_engine_version(
            cur,
            version_code="two",
            git_commit_hash=commit,
            image_tag=image_tag,
        )


def test_snapshot_versions_register_and_resolve(
    cur,
):
    suffix = uuid.uuid4().hex

    basis_manifest = _manifest(
        f"basis-{suffix}",
        "c" * 64,
    )
    assumption_manifest = _manifest(
        f"assumption-{suffix}",
        "d" * 64,
    )

    basis_object = (
        register_snapshot_manifest_object(
            cur,
            manifest=basis_manifest,
            kind="basis",
            bucket="integration",
            object_key=(
                f"manifests/{suffix}/basis.tsv"
            ),
            version_id="v1",
        )
    )

    assumption_object = (
        register_snapshot_manifest_object(
            cur,
            manifest=assumption_manifest,
            kind="assumption",
            bucket="integration",
            object_key=(
                f"manifests/{suffix}/assumption.tsv"
            ),
            version_id="v1",
        )
    )

    basis_id = register_basis_version(
        cur,
        version_code=(
            basis_manifest.version_code
        ),
        manifest_object_id=(
            basis_object
        ),
        bundle_hash=(
            basis_manifest.bundle_hash
        ),
    )

    assert basis_id == register_basis_version(
        cur,
        version_code=(
            basis_manifest.version_code
        ),
        manifest_object_id=(
            basis_object
        ),
        bundle_hash=(
            basis_manifest.bundle_hash
        ),
    )

    assumption_id = (
        register_assumption_version(
            cur,
            version_code=(
                assumption_manifest.version_code
            ),
            manifest_object_id=(
                assumption_object
            ),
            bundle_hash=(
                assumption_manifest.bundle_hash
            ),
        )
    )

    commit = "e" * 40
    image_tag = (
        "integration-"
        + suffix
    )

    engine_id = register_engine_version(
        cur,
        version_code="integration",
        git_commit_hash=commit,
        image_tag=image_tag,
    )

    versions = resolve_run_versions(
        cur,
        git_commit_hash=commit,
        image_tag=image_tag,
        basis_version_code=(
            basis_manifest.version_code
        ),
        assumption_version_code=(
            assumption_manifest.version_code
        ),
    )

    assert (
        versions.engine_version_id
        == engine_id
    )
    assert (
        versions.basis_version_id
        == basis_id
    )
    assert (
        versions.assumption_version_id
        == assumption_id
    )


def test_snapshot_version_rejects_hash_mismatch(
    cur,
):
    suffix = uuid.uuid4().hex

    manifest = _manifest(
        f"basis-{suffix}",
        "f" * 64,
    )

    object_id = register_stored_object(
        cur,
        StoredObject(
            bucket="integration",
            object_key=(
                f"manifests/{suffix}.tsv"
            ),
            version_id="v1",
            zone="REFERENCE",
            object_type_code=(
                "BASIS_MANIFEST"
            ),
            size_bytes=10,
            sha256="f" * 64,
        ),
    )

    register_basis_version(
        cur,
        version_code=(
            manifest.version_code
        ),
        manifest_object_id=object_id,
        bundle_hash="f" * 64,
    )

    with pytest.raises(
        ValueError,
        match="bundle_hash",
    ):
        register_basis_version(
            cur,
            version_code=(
                manifest.version_code
            ),
            manifest_object_id=object_id,
            bundle_hash="0" * 64,
        )
