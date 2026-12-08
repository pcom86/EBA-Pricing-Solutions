"""Immutable engine, basis, and assumption version registration."""

from __future__ import annotations

from dataclasses import dataclass
import hashlib
from pathlib import Path
from uuid import UUID

from .hashing import validate_sha256_hex
from .objects import (
    StoredObject,
    register_stored_object,
)
from .runs import RunVersions


DERIVED_SNAPSHOT_FILES = frozenset(
    {
        "_snapshot_bundle.zip",
    }
)


@dataclass(frozen=True, slots=True)
class SnapshotManifest:
    version_code: str
    file_count: int
    total_bytes: int
    manifest_text: str
    bundle_hash: str

    def __post_init__(self) -> None:
        if not self.version_code.strip():
            raise ValueError(
                "version_code must not be empty"
            )

        if self.file_count < 1:
            raise ValueError(
                "file_count must be >= 1"
            )

        if self.total_bytes < 0:
            raise ValueError(
                "total_bytes must be >= 0"
            )

        validate_sha256_hex(
            self.bundle_hash,
            field="bundle_hash",
        )


def build_snapshot_manifest(
    folder: str | Path,
) -> SnapshotManifest:
    """Hash canonical snapshot files independently of timestamps/order."""
    root = Path(folder)

    if not root.is_dir():
        raise FileNotFoundError(root)

    rows = []

    for path in sorted(
        p
        for p in root.rglob("*")
        if p.is_file()
        and p.name
        not in DERIVED_SNAPSHOT_FILES
    ):
        relative = path.relative_to(
            root
        ).as_posix()

        size = path.stat().st_size

        digest = hashlib.sha256(
            path.read_bytes()
        ).hexdigest()

        rows.append(
            (
                relative,
                size,
                digest,
            )
        )

    if not rows:
        raise ValueError(
            f"Snapshot folder has no canonical files: {root}"
        )

    manifest_text = "\n".join(
        f"{relative}\t{size}\t{digest}"
        for relative, size, digest in rows
    )

    bundle_hash = hashlib.sha256(
        manifest_text.encode("utf-8")
    ).hexdigest()

    return SnapshotManifest(
        version_code=root.name,
        file_count=len(rows),
        total_bytes=sum(
            size
            for _, size, _ in rows
        ),
        manifest_text=manifest_text,
        bundle_hash=bundle_hash,
    )


def _uuid_text(value) -> str:
    return str(UUID(str(value)))


def register_engine_version(
    cursor,
    *,
    version_code: str,
    git_commit_hash: str,
    image_tag: str | None = None,
    dependency_lock_hash: str | None = None,
) -> str:
    """Resolve or register one immutable engine build."""
    code = version_code.strip()

    if not code:
        raise ValueError(
            "version_code must not be empty"
        )

    commit = git_commit_hash.strip().lower()

    if (
        len(commit) != 40
        or any(
            character not in "0123456789abcdef"
            for character in commit
        )
    ):
        raise ValueError(
            "git_commit_hash must be 40 hexadecimal characters"
        )

    lock_hash = (
        None
        if dependency_lock_hash is None
        else validate_sha256_hex(
            dependency_lock_hash,
            field="dependency_lock_hash",
        )
    )

    row = cursor.execute(
        """
        SELECT
            engine_version_id,
            version_code,
            dependency_lock_hash
        FROM pricing.engine_version
        WHERE git_commit_hash = ?
          AND (
                image_tag = ?
                OR (
                    image_tag IS NULL
                    AND ? IS NULL
                )
              )
        """,
        commit,
        image_tag,
        image_tag,
    ).fetchone()

    if row is not None:
        mismatches = []

        if row.version_code != code:
            mismatches.append(
                "version_code"
            )

        existing_lock = (
            None
            if row.dependency_lock_hash
            is None
            else row.dependency_lock_hash.lower()
        )

        if existing_lock != lock_hash:
            mismatches.append(
                "dependency_lock_hash"
            )

        if mismatches:
            raise ValueError(
                "Existing engine version does not "
                "match immutable metadata: "
                + ", ".join(mismatches)
            )

        return _uuid_text(
            row.engine_version_id
        )

    engine_version_id = cursor.execute(
        """
        INSERT INTO pricing.engine_version (
            version_code,
            image_tag,
            git_commit_hash,
            dependency_lock_hash
        )
        OUTPUT INSERTED.engine_version_id
        VALUES (?, ?, ?, ?)
        """,
        code,
        image_tag,
        commit,
        lock_hash,
    ).fetchval()

    return _uuid_text(
        engine_version_id
    )


def _register_snapshot_version(
    cursor,
    *,
    table_name: str,
    id_column: str,
    version_code: str,
    manifest_object_id: UUID | str,
    bundle_hash: str,
) -> str:
    if table_name not in {
        "basis_version",
        "assumption_version",
    }:
        raise ValueError(
            "Unsupported snapshot version table"
        )

    if id_column not in {
        "basis_version_id",
        "assumption_version_id",
    }:
        raise ValueError(
            "Unsupported snapshot version ID column"
        )

    code = version_code.strip()

    if not code:
        raise ValueError(
            "version_code must not be empty"
        )

    normalized_hash = validate_sha256_hex(
        bundle_hash,
        field="bundle_hash",
    )

    manifest_id = _uuid_text(
        manifest_object_id
    )

    row = cursor.execute(
        f"""
        SELECT
            {id_column},
            manifest_object_id,
            bundle_hash
        FROM pricing.{table_name}
        WHERE version_code = ?
        """,
        code,
    ).fetchone()

    if row is not None:
        mismatches = []

        if (
            _uuid_text(row.manifest_object_id)
            != manifest_id
        ):
            mismatches.append(
                "manifest_object_id"
            )

        if (
            row.bundle_hash.lower()
            != normalized_hash
        ):
            mismatches.append(
                "bundle_hash"
            )

        if mismatches:
            raise ValueError(
                f"Existing {table_name} {code!r} "
                "does not match immutable metadata: "
                + ", ".join(mismatches)
            )

        return _uuid_text(
            getattr(row, id_column)
        )

    version_id = cursor.execute(
        f"""
        INSERT INTO pricing.{table_name} (
            version_code,
            manifest_object_id,
            bundle_hash
        )
        OUTPUT INSERTED.{id_column}
        VALUES (?, ?, ?)
        """,
        code,
        manifest_id,
        normalized_hash,
    ).fetchval()

    return _uuid_text(version_id)


def register_basis_version(
    cursor,
    *,
    version_code: str,
    manifest_object_id: UUID | str,
    bundle_hash: str,
) -> str:
    return _register_snapshot_version(
        cursor,
        table_name="basis_version",
        id_column="basis_version_id",
        version_code=version_code,
        manifest_object_id=manifest_object_id,
        bundle_hash=bundle_hash,
    )


def register_assumption_version(
    cursor,
    *,
    version_code: str,
    manifest_object_id: UUID | str,
    bundle_hash: str,
) -> str:
    return _register_snapshot_version(
        cursor,
        table_name="assumption_version",
        id_column="assumption_version_id",
        version_code=version_code,
        manifest_object_id=manifest_object_id,
        bundle_hash=bundle_hash,
    )


def register_snapshot_manifest_object(
    cursor,
    *,
    manifest: SnapshotManifest,
    kind: str,
    bucket: str,
    object_key: str,
    version_id: str,
    created_by: UUID | str | None = None,
) -> str:
    """Register the canonical manifest as immutable reference metadata."""
    normalized_kind = kind.strip().lower()

    if normalized_kind not in {
        "basis",
        "assumption",
    }:
        raise ValueError(
            "kind must be 'basis' or 'assumption'"
        )

    manifest_bytes = (
        manifest.manifest_text.encode(
            "utf-8"
        )
    )

    return register_stored_object(
        cursor,
        StoredObject(
            bucket=bucket,
            object_key=object_key,
            version_id=version_id,
            zone="REFERENCE",
            object_type_code=(
                f"{normalized_kind.upper()}_MANIFEST"
            ),
            content_type=(
                "text/tab-separated-values"
            ),
            size_bytes=len(
                manifest_bytes
            ),
            sha256=manifest.bundle_hash,
            original_name=(
                f"{manifest.version_code}.manifest.tsv"
            ),
            created_by=created_by,
        ),
    )


def resolve_run_versions(
    cursor,
    *,
    git_commit_hash: str,
    image_tag: str | None,
    basis_version_code: str,
    assumption_version_code: str,
) -> RunVersions:
    """Resolve existing immutable version rows without creating them."""
    commit = git_commit_hash.strip().lower()

    engine = cursor.execute(
        """
        SELECT engine_version_id
        FROM pricing.engine_version
        WHERE git_commit_hash = ?
          AND (
                image_tag = ?
                OR (
                    image_tag IS NULL
                    AND ? IS NULL
                )
              )
        """,
        commit,
        image_tag,
        image_tag,
    ).fetchone()

    if engine is None:
        raise KeyError(
            "Engine version is not registered"
        )

    basis = cursor.execute(
        """
        SELECT basis_version_id
        FROM pricing.basis_version
        WHERE version_code = ?
        """,
        basis_version_code.strip(),
    ).fetchone()

    if basis is None:
        raise KeyError(
            f"Basis version is not registered: "
            f"{basis_version_code!r}"
        )

    assumption = cursor.execute(
        """
        SELECT assumption_version_id
        FROM pricing.assumption_version
        WHERE version_code = ?
        """,
        assumption_version_code.strip(),
    ).fetchone()

    if assumption is None:
        raise KeyError(
            f"Assumption version is not registered: "
            f"{assumption_version_code!r}"
        )

    return RunVersions(
        engine_version_id=_uuid_text(
            engine.engine_version_id
        ),
        basis_version_id=_uuid_text(
            basis.basis_version_id
        ),
        assumption_version_id=_uuid_text(
            assumption.assumption_version_id
        ),
    )
