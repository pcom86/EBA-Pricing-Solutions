# built-by: memberstore1
"""
dataio/member_store.py
----------------------
Member census <-> parquet bytes. Pure functions: no Qt, no app state, no disk I/O (the caller
decides where the bytes live), so it can be unit-tested and reused by any container format.

Design rules
  * The schema is DERIVED from the MemberRow dataclass and is always explicit. Letting polars
    infer it types an all-empty column (category_flag, nra, waiver_pct) as Null, which breaks the
    day that column holds data.
  * Text columns (gender, status, dob, member_id ...) stay raw strings. The grid accepts bad
    values on purpose and validate_census flags them; a typed column would reject them. IDs keep
    their leading zeros.
  * MemberRow.computed (pricing scratch cache) is never stored - same rule as
    dataio/state_persistence.py. Everything else is stored, including the flag/comment columns:
    empty columns cost almost nothing in parquet.
  * Row order is preserved, blank pad rows included.
  * Loading tolerates older/newer files: a missing column takes the dataclass default and an
    unknown column is ignored (same behaviour as the JSON loader).
"""
from __future__ import annotations

import io
import typing
from dataclasses import fields as dc_fields
from functools import lru_cache
from typing import List

import polars as pl

from rules.member_data import MemberRow

_TRANSIENT = {"computed"}


def _dtype_for(tp):
    args = [a for a in typing.get_args(tp) if a is not type(None)]
    base = args[0] if args else tp
    if base is str:
        return pl.Utf8
    if base is int:
        return pl.Int64
    if base is float:
        return pl.Float64
    raise TypeError("member_store: unsupported MemberRow field type %r" % (tp,))


@lru_cache(maxsize=1)
def schema() -> dict:
    """{column name: polars dtype} in MemberRow field order, without transient fields.
    Treat the returned dict as read-only (it is cached)."""
    hints = typing.get_type_hints(MemberRow)
    return {f.name: _dtype_for(hints[f.name]) for f in dc_fields(MemberRow) if f.name not in _TRANSIENT}


def _coerce(value, dtype, row, name):
    if dtype == pl.Utf8:
        if value is None:
            return ""
        return value if isinstance(value, str) else str(value)
    if value is None or (isinstance(value, str) and value == ""):
        return None
    if isinstance(value, bool) or not isinstance(value, (int, float)):
        raise ValueError("member_store: row %d field %r holds %r (%s); expected a number or empty"
                         % (row, name, value, type(value).__name__))
    if value != value:           # NaN -> empty, so there is only one way to say 'no value'
        return None
    if dtype == pl.Int64:
        try:
            iv = int(value)
        except (OverflowError, ValueError):
            iv = None
        if iv is None or iv != value:
            raise ValueError("member_store: row %d field %r holds %r; expected a whole number" % (row, name, value))
        return iv
    return float(value)


def rows_to_parquet_bytes(rows) -> bytes:
    """MemberRow list -> parquet bytes (explicit schema, row order preserved)."""
    sch = schema()
    cols = {n: [] for n in sch}
    for i, r in enumerate(rows):
        for n, dt in sch.items():
            cols[n].append(_coerce(getattr(r, n, None), dt, i, n))
    df = pl.DataFrame(cols, schema=sch)
    buf = io.BytesIO()
    df.write_parquet(buf)
    return buf.getvalue()


def rows_from_parquet_bytes(data: bytes) -> List[MemberRow]:
    """Parquet bytes -> MemberRow list. Missing columns take the dataclass default, unknown
    columns are ignored, null text becomes an empty string."""
    sch = schema()
    try:
        df = pl.read_parquet(io.BytesIO(data))
    except (pl.exceptions.PolarsError, OSError, EOFError, ValueError, TypeError):
        pass
    else:
        return _rows_from_frame(df, sch)
    raise ValueError("member_store: unreadable member data")


def _rows_from_frame(df, sch):
    known = [c for c in df.columns if c in sch]
    if not known:
        raise ValueError("member_store: file has none of the expected member columns")
    try:
        df = df.select([pl.col(c).cast(sch[c]) for c in known])
    except (pl.exceptions.PolarsError, ValueError, TypeError):
        pass
    else:
        return _member_rows(df, known, sch)
    for column in known:
        try:
            df.select(pl.col(column).cast(sch[column]))
        except (pl.exceptions.PolarsError, ValueError, TypeError):
            break
    else:
        raise ValueError("member_store: invalid member column type or value")
    raise ValueError("member_store: invalid member column '%s' type or value" % column)


def _member_rows(df, known, sch):
    text = {c for c in known if sch[c] == pl.Utf8}
    out = []
    try:
        for rec in df.iter_rows(named=True):
            kw = {c: ("" if (v is None and c in text) else v) for c, v in rec.items()}
            out.append(MemberRow(**kw))
    except (pl.exceptions.PolarsError, ValueError, TypeError, OverflowError):
        pass
    else:
        return out
    raise ValueError("member_store: invalid member data")
