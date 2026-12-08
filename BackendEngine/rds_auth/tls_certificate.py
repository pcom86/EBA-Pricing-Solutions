"""PostgreSQL TLS settings for verifying Amazon RDS server certificates."""

from __future__ import annotations

import os
from importlib import import_module
from pathlib import Path
from typing import Any


def get_psycopg_ssl_options(
    ca_bundle_path: str | os.PathLike[str],
) -> dict[str, str]:
    """Return psycopg 3 options that verify the RDS CA chain and endpoint hostname.

    ``ca_bundle_path`` must point to an Amazon RDS CA certificate bundle file.
    """
    resolved_path = Path(ca_bundle_path).expanduser().resolve()
    if not resolved_path.is_file():
        raise FileNotFoundError(
            f"RDS CA bundle does not exist or is not a file: {resolved_path}"
        )

    return {
        "sslmode": "verify-full",
        "sslrootcert": str(resolved_path),
    }


def connect(
    *,
    ca_bundle_path: str | os.PathLike[str],
    **connection_parameters: Any,
) -> Any:
    """Open a psycopg 3 connection with RDS ``verify-full`` enabled.

    The TLS options from this package take precedence over values in
    ``connection_parameters`` so verification cannot be disabled accidentally.
    """
    ssl_options = get_psycopg_ssl_options(ca_bundle_path)
    connection_parameters.update(ssl_options)

    try:
        psycopg = import_module("psycopg")
    except ImportError as exc:
        raise RuntimeError(
            "psycopg 3 is required to open a PostgreSQL connection."
        ) from exc

    return psycopg.connect(**connection_parameters)
