"""Dependency-light persistence manifest preflight."""

from __future__ import annotations

from dataclasses import dataclass
import json
from pathlib import Path
from typing import Mapping


MANIFEST_SCHEMA_VERSION = "1.0"


@dataclass(frozen=True, slots=True)
class PersistenceManifestPreflight:
    path: Path
    schema_version: str
    quote_names: frozenset[str]

    def require_entries(
        self,
        ctr_paths,
    ) -> None:
        missing = sorted(
            {
                Path(ctr_path).name
                for ctr_path in ctr_paths
                if Path(ctr_path).name
                not in self.quote_names
            }
        )

        if missing:
            raise ValueError(
                "Persistence manifest has no entries for: "
                + ", ".join(missing)
            )


def _require_mapping(
    value,
    field: str,
) -> Mapping:
    if not isinstance(value, dict):
        raise ValueError(
            f"{field} must be an object"
        )

    return value


def preflight_persistence_manifest(
    path: str | Path,
) -> PersistenceManifestPreflight:
    manifest_path = Path(
        path
    ).expanduser().resolve()

    try:
        root = json.loads(
            manifest_path.read_text(
                encoding="utf-8-sig"
            )
        )
    except (OSError, ValueError) as exc:
        raise ValueError(
            "Cannot read persistence manifest: "
            f"{manifest_path}"
        ) from exc

    root = _require_mapping(
        root,
        "manifest",
    )

    unknown = set(root) - {
        "schema_version",
        "quotes",
    }

    if unknown:
        raise ValueError(
            "Unknown manifest fields: "
            + ", ".join(sorted(unknown))
        )

    schema_version = root.get(
        "schema_version"
    )

    if (
        schema_version
        != MANIFEST_SCHEMA_VERSION
    ):
        raise ValueError(
            "Unsupported persistence manifest "
            f"schema_version={schema_version!r}"
        )

    quotes = _require_mapping(
        root.get("quotes"),
        "quotes",
    )

    if not quotes:
        raise ValueError(
            "Persistence manifest must contain quotes"
        )

    if any(
        not isinstance(name, str)
        or not name.strip()
        for name in quotes
    ):
        raise ValueError(
            "CTR manifest keys must be "
            "non-empty strings"
        )

    return PersistenceManifestPreflight(
        path=manifest_path,
        schema_version=schema_version,
        quote_names=frozenset(
            name.strip()
            for name in quotes
        ),
    )
