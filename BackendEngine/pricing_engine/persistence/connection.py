"""SQL Server connection and transaction helpers."""

from __future__ import annotations

from contextlib import contextmanager
from typing import Iterator

import pyodbc


@contextmanager
def connect_transaction(
    connection_string: str,
    *,
    timeout: int = 30,
) -> Iterator[pyodbc.Connection]:
    """Open one explicit SQL transaction.

    Commits only if the caller completes successfully.
    Any exception rolls back the transaction before re-raising.
    """
    connection = pyodbc.connect(
        connection_string,
        timeout=timeout,
        autocommit=False,
    )

    try:
        yield connection
        connection.commit()
    except Exception:
        connection.rollback()
        raise
    finally:
        connection.close()
