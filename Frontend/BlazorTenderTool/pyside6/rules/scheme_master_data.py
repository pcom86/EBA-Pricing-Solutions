"""Scheme-level dropdown options, keyed lookup tables and date bounds for the Scheme page,
sourced from the Combined Tech Tool's Main Menu (via the Parquet files built by
master_to_parquet.py from shared/master-data/scheme/tender_tool_master_validations.xlsx).

This is the ONLY place Scheme-page validation data should live. If you need a new option or a
changed rate, edit tender_tool_master_validations.xlsx and re-run master_to_parquet.py - do NOT
hardcode values here or in ui/scheme_page.py. Fails loudly at import time if a parquet is
missing, rather than silently falling back to guessed values - Scheme-page fields must never
drift from the Tech Tool's real Main Menu again."""
import json
from datetime import date

import polars as pl
import functools
import logging
from datetime import datetime
from rules.shared_data_paths import REPOSITORY_ROOT, SCHEME_MASTER_DATA_DIR

_log = logging.getLogger(__name__)

_BASE = REPOSITORY_ROOT
_PARQUET_PATH = SCHEME_MASTER_DATA_DIR / "master_validation_list.parquet"
_CROSS_RULES_PATH = _BASE / "cross_field_rules.parquet"
_DOER_CHECKER_PATH = SCHEME_MASTER_DATA_DIR / "doer_checker.parquet"
_INDUSTRY_MAP_PATH = SCHEME_MASTER_DATA_DIR / "industry_map.parquet"


def _require(path):
    if not path.exists():
        raise FileNotFoundError(
            f"{path.name} not found at {path}. "
            "Run master_to_parquet.py against "
            "shared/master-data/scheme/tender_tool_master_validations.xlsx first."
        )


def _load_fields():
    _require(_PARQUET_PATH)
    df = pl.read_parquet(_PARQUET_PATH)
    by_label = {}
    commission_bands = []
    for row in df.iter_rows(named=True):
        label = row["label"]
        if row["field_type"] == "keyed_table":
            commission_bands = json.loads(row["resolved_options"]) if row["resolved_options"] else []
        by_label[label] = row
    return by_label, commission_bands


_FIELDS, _COMMISSION_BANDS = _load_fields()


def options(label, default=None):
    """Dropdown options for a Main Menu field, by its exact label (e.g. 'Quote Type')."""
    row = _FIELDS.get(label)
    if not row or not row.get("resolved_options"):
        return list(default or [])
    return json.loads(row["resolved_options"])


def field_min_date(label, default=None):
    """The min-bound date for a Main Menu date field (e.g. 'Calculation Date'), if any.

    Accepts ISO dates with or without a time part ('2022-01-01', '2022-01-01 00:00:00',
    '2022/01/01') and date/datetime values. An unparseable bound is LOGGED (once per label and
    value) and the caller's default is used - previously it silently disabled the check."""
    row = _FIELDS.get(label)
    raw = row.get("min_value") if row else None
    if raw is None or (isinstance(raw, str) and not raw.strip()):
        return default
    parsed = _parse_bound_date(raw)
    if parsed is None:
        _warn_unparseable_bound(label, str(raw))
        return default
    return parsed


def _parse_bound_date(raw):
    """date for an ISO-like value, or None."""
    if isinstance(raw, datetime):
        return raw.date()
    if isinstance(raw, date):
        return raw
    text = str(raw).strip().replace("/", "-")
    try:
        return date.fromisoformat(text[:10])
    except ValueError:
        return None


@functools.lru_cache(maxsize=None)
def _warn_unparseable_bound(label, raw):
    _log.warning("Main Menu min bound for %r is not a date (%r); the default bound is used. "
                 "Fix it in tender_tool_master_validations.xlsx and re-run master_to_parquet.py.",
                 label, raw)


def commission_band(country: str, intermediary: str):
    """[{band, rate, threshold}, ...] for a Country + Intermediary pair, sorted by band.
    'No Commission' applies regardless of intermediary (stored with intermediary='*')."""
    key_intermediary = "*" if country == "No Commission" else intermediary
    rows = [r for r in _COMMISSION_BANDS
            if r["country"] == country and r["intermediary"] == key_intermediary]
    return sorted(rows, key=lambda r: r["band"])


def _load_cross_rules():
    if not _CROSS_RULES_PATH.exists():
        return []
    return pl.read_parquet(_CROSS_RULES_PATH).to_dicts()


CROSS_FIELD_RULES = _load_cross_rules()


# ------------------------------------------------------------------
# Doer / Checker — keyed by (role, quote_type). Doer's list and Checker's list genuinely
# differ even for the same Quote Type (confirmed against the live Tech Tool) - do not merge
# or dedupe these into a single shared staff list.
# ------------------------------------------------------------------
def _load_doer_checker():
    if not _DOER_CHECKER_PATH.exists():
        return {}
    df = pl.read_parquet(_DOER_CHECKER_PATH)
    out = {}
    for row in df.iter_rows(named=True):
        key = (row["role"], row["quote_type"])
        out.setdefault(key, []).append(row["name"])
    return out


_DOER_CHECKER = _load_doer_checker()


def doer_checker_options(role: str, quote_type: str):
    """Doer or Checker name list for a given Quote Type. role is 'Doer' or 'Checker';
    quote_type is one of 'Review', 'New Business', 'Quote' (the Main Menu Quote Type values)."""
    return list(_DOER_CHECKER.get((role, quote_type), []))


# ------------------------------------------------------------------
# Industry -> Secondary Industry filter
# ------------------------------------------------------------------
def _load_industry_map():
    if not _INDUSTRY_MAP_PATH.exists():
        return {}
    df = pl.read_parquet(_INDUSTRY_MAP_PATH)
    out = {}
    for row in df.iter_rows(named=True):
        out.setdefault(row["primary_industry"], []).append(row["secondary_industry"])
    return out


_INDUSTRY_MAP = _load_industry_map()


def secondary_industry_options(primary_industry: str):
    """Secondary Industry options for a given Primary Industry - mirrors the Tech Tool's
    live FILTER() on Assumptions!O83, keyed by Main Menu!C52 (Industry_Selected)."""
    return list(_INDUSTRY_MAP.get(primary_industry, []))
