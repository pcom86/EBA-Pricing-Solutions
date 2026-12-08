"""Validated application manifest for production pricing persistence."""

from __future__ import annotations

from dataclasses import dataclass
import json
from pathlib import Path
from typing import Mapping

import polars as pl

from .connection import connect_transaction
from .integration import (
    PricingPersistencePlan,
    PricingQuoteIdentity,
)
from .mapper import resolve_member_source_role
from .objects import StoredObject
from .versions import resolve_run_versions


MANIFEST_SCHEMA_VERSION = "1.0"


def _require_mapping(
    value,
    field: str,
) -> Mapping:
    if not isinstance(value, dict):
        raise ValueError(
            f"{field} must be an object"
        )

    return value


def _reject_unknown(
    value: Mapping,
    allowed: set[str],
    field: str,
) -> None:
    unknown = set(value) - allowed

    if unknown:
        raise ValueError(
            f"Unknown {field} fields: "
            + ", ".join(sorted(unknown))
        )


def _require_text(
    value,
    field: str,
) -> str:
    if not isinstance(value, str) or not value.strip():
        raise ValueError(
            f"{field} must not be empty"
        )

    return value.strip()


@dataclass(frozen=True, slots=True)
class PersistenceVersionReference:
    git_commit_hash: str
    image_tag: str | None
    basis_version_code: str
    assumption_version_code: str

    def __post_init__(self) -> None:
        commit = self.git_commit_hash.strip()

        if (
            len(commit) != 40
            or any(
                character not in "0123456789abcdefABCDEF"
                for character in commit
            )
        ):
            raise ValueError(
                "git_commit_hash must be a 40-character "
                "hexadecimal Git commit"
            )

        if (
            self.image_tag is not None
            and not self.image_tag.strip()
        ):
            raise ValueError(
                "image_tag must not be empty when supplied"
            )

        _require_text(
            self.basis_version_code,
            "basis_version_code",
        )
        _require_text(
            self.assumption_version_code,
            "assumption_version_code",
        )


@dataclass(frozen=True, slots=True)
class QuotePersistenceManifest:
    identity: PricingQuoteIdentity
    versions: PersistenceVersionReference
    source_objects: Mapping[str, StoredObject]
    batch_slot: int = 1
    requested_by: str | None = None
    workbench_version: str | None = None
    correlation_id: str | None = None

    def __post_init__(self) -> None:
        if not 1 <= self.batch_slot <= 6:
            raise ValueError(
                "batch_slot must be between 1 and 6"
            )

        if not self.source_objects:
            raise ValueError(
                "source_objects must not be empty"
            )


@dataclass(frozen=True, slots=True)
class PricingPersistenceManifest:
    schema_version: str
    quotes: Mapping[str, QuotePersistenceManifest]

    def __post_init__(self) -> None:
        if self.schema_version != MANIFEST_SCHEMA_VERSION:
            raise ValueError(
                "Unsupported persistence manifest "
                f"schema_version={self.schema_version!r}"
            )

        if not self.quotes:
            raise ValueError(
                "Persistence manifest must contain quotes"
            )

    def quote_for_path(
        self,
        ctr_path: str | Path,
    ) -> QuotePersistenceManifest:
        key = Path(ctr_path).name

        try:
            return self.quotes[key]
        except KeyError as exc:
            raise KeyError(
                f"No persistence manifest entry for CTR {key!r}"
            ) from exc


def _parse_identity(
    value,
) -> PricingQuoteIdentity:
    data = _require_mapping(
        value,
        "identity",
    )

    allowed = {
        "scheme_business_key",
        "scheme_name",
        "quote_sequence",
        "quote_type_code",
        "quote_group_code",
        "chorus_quote_number",
        "chorus_gapq",
        "tender_number",
        "external_quote_number",
        "version_number",
        "quote_context_code",
        "status_code",
        "config_schema_version",
    }

    _reject_unknown(
        data,
        allowed,
        "identity",
    )

    required = {
        "scheme_business_key",
        "scheme_name",
        "quote_sequence",
        "quote_type_code",
        "quote_group_code",
    }

    missing = required - set(data)

    if missing:
        raise ValueError(
            "Missing identity fields: "
            + ", ".join(sorted(missing))
        )

    return PricingQuoteIdentity(
        **data
    )


def _parse_versions(
    value,
) -> PersistenceVersionReference:
    data = _require_mapping(
        value,
        "versions",
    )

    allowed = {
        "git_commit_hash",
        "image_tag",
        "basis_version_code",
        "assumption_version_code",
    }

    _reject_unknown(
        data,
        allowed,
        "versions",
    )

    required = {
        "git_commit_hash",
        "basis_version_code",
        "assumption_version_code",
    }

    missing = required - set(data)

    if missing:
        raise ValueError(
            "Missing versions fields: "
            + ", ".join(sorted(missing))
        )

    return PersistenceVersionReference(
        git_commit_hash=data[
            "git_commit_hash"
        ],
        image_tag=data.get(
            "image_tag"
        ),
        basis_version_code=data[
            "basis_version_code"
        ],
        assumption_version_code=data[
            "assumption_version_code"
        ],
    )


def _parse_source_object(
    value,
    role: str,
) -> StoredObject:
    data = _require_mapping(
        value,
        f"source_objects.{role}",
    )

    allowed = {
        "bucket",
        "object_key",
        "version_id",
        "zone",
        "object_type_code",
        "size_bytes",
        "sha256",
        "content_type",
        "original_name",
        "created_by",
    }

    _reject_unknown(
        data,
        allowed,
        f"source_objects.{role}",
    )

    required = {
        "bucket",
        "object_key",
        "version_id",
        "zone",
        "object_type_code",
        "size_bytes",
        "sha256",
    }

    missing = required - set(data)

    if missing:
        raise ValueError(
            f"Missing source_objects.{role} fields: "
            + ", ".join(sorted(missing))
        )

    return StoredObject(
        **data
    )


def _parse_quote(
    value,
) -> QuotePersistenceManifest:
    data = _require_mapping(
        value,
        "quote",
    )

    allowed = {
        "identity",
        "versions",
        "source_objects",
        "batch_slot",
        "requested_by",
        "workbench_version",
        "correlation_id",
    }

    _reject_unknown(
        data,
        allowed,
        "quote",
    )

    required = {
        "identity",
        "versions",
        "source_objects",
    }

    missing = required - set(data)

    if missing:
        raise ValueError(
            "Missing quote fields: "
            + ", ".join(sorted(missing))
        )

    raw_sources = _require_mapping(
        data["source_objects"],
        "source_objects",
    )

    sources = {
        role: _parse_source_object(
            source,
            role,
        )
        for role, source in raw_sources.items()
    }

    return QuotePersistenceManifest(
        identity=_parse_identity(
            data["identity"]
        ),
        versions=_parse_versions(
            data["versions"]
        ),
        source_objects=sources,
        batch_slot=data.get(
            "batch_slot",
            1,
        ),
        requested_by=data.get(
            "requested_by"
        ),
        workbench_version=data.get(
            "workbench_version"
        ),
        correlation_id=data.get(
            "correlation_id"
        ),
    )


def load_persistence_manifest(
    path: str | Path,
) -> PricingPersistenceManifest:
    manifest_path = Path(path)

    try:
        data = json.loads(
            manifest_path.read_text(
                encoding="utf-8-sig"
            )
        )
    except (OSError, ValueError) as exc:
        raise ValueError(
            f"Cannot read persistence manifest: "
            f"{manifest_path}"
        ) from exc

    root = _require_mapping(
        data,
        "manifest",
    )

    _reject_unknown(
        root,
        {
            "schema_version",
            "quotes",
        },
        "manifest",
    )

    if "schema_version" not in root:
        raise ValueError(
            "Missing manifest field: schema_version"
        )

    if "quotes" not in root:
        raise ValueError(
            "Missing manifest field: quotes"
        )

    raw_quotes = _require_mapping(
        root["quotes"],
        "quotes",
    )

    quotes = {
        _require_text(
            key,
            "CTR manifest key",
        ): _parse_quote(value)
        for key, value in raw_quotes.items()
    }

    return PricingPersistenceManifest(
        schema_version=root[
            "schema_version"
        ],
        quotes=quotes,
    )


def required_member_roles(
    ctr,
    all_results: Mapping[
        str,
        pl.DataFrame,
    ],
) -> tuple[str, ...]:
    roles = {
        resolve_member_source_role(
            product_key,
            ctr,
        )
        for product_key, frame
        in all_results.items()
        if (
            product_key != "ext_fc"
            and "member_no" in frame.columns
        )
    }

    return tuple(sorted(roles))


def validate_required_source_objects(
    *,
    ctr,
    all_results: Mapping[
        str,
        pl.DataFrame,
    ],
    source_objects: Mapping[
        str,
        StoredObject,
    ],
) -> tuple[str, ...]:
    required = required_member_roles(
        ctr,
        all_results,
    )

    missing = [
        role
        for role in required
        if role not in source_objects
    ]

    if missing:
        raise ValueError(
            "Persistence manifest is missing required "
            "member source roles: "
            + ", ".join(missing)
        )

    return required


def resolve_persistence_plan(
    connection_string: str,
    *,
    quote: QuotePersistenceManifest,
    ctr,
    all_results: Mapping[
        str,
        pl.DataFrame,
    ],
) -> PricingPersistencePlan:
    if not connection_string.strip():
        raise ValueError(
            "connection_string must not be empty"
        )

    validate_required_source_objects(
        ctr=ctr,
        all_results=all_results,
        source_objects=(
            quote.source_objects
        ),
    )

    with connect_transaction(
        connection_string
    ) as connection:
        versions = resolve_run_versions(
            connection.cursor(),
            git_commit_hash=(
                quote.versions.git_commit_hash
            ),
            image_tag=(
                quote.versions.image_tag
            ),
            basis_version_code=(
                quote.versions.basis_version_code
            ),
            assumption_version_code=(
                quote.versions.assumption_version_code
            ),
        )

    return PricingPersistencePlan(
        identity=quote.identity,
        versions=versions,
        source_objects=(
            quote.source_objects
        ),
        batch_slot=quote.batch_slot,
        requested_by=(
            quote.requested_by
        ),
        workbench_version=(
            quote.workbench_version
        ),
        correlation_id=(
            quote.correlation_id
        ),
    )
