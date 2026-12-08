"""
dataio/state_persistence.py
----------------------------
Full-fidelity JSON save/load for the in-memory SchemeState (every quote: scheme inputs,
selections, allocation, flat benefit cells, rich GIP/TIP/Ext-FC benefit details, census,
premium refund settings). This is a round-trip "save my work" format - distinct from
dataio/importer.py (one-way external tender-extraction JSON) and dataio/ctr_export.py
(one-way .ctr workbook export). Used by autosave/crash-recovery and by an explicit
"Save Progress" / "Open Progress" action.

Design: a small generic recursive (de)serializer keyed on a CLASS_REGISTRY of every
dataclass that can appear in the object graph (core state classes, every product's
Category dataclass, every benefit_details rich-editor dataclass and its nested classes).
Each dataclass instance is serialized as {"__dataclass__": "ClassName", "fields": {...}},
so a polymorphic slot (e.g. Quote.benefits["GLA"][1000] being a GLACategory vs
Quote.benefits["LSDB"][1000] being an LSDBCategory) round-trips correctly purely from
its own embedded class name - no separate code-based dispatch table needed, and no
product's class gets missed as long as it is in CLASS_REGISTRY (built by introspecting
products.PRODUCTS directly, so a future new product is automatically covered).

date -> {"__date__": "YYYY-MM-DD"}; set -> {"__set__": [sorted...]};
dict -> {"__dict__": [[key, value], ...]} (list-of-pairs so int category-code keys
round-trip exactly as ints, not coerced to strings).

MemberRow.computed (a pricing-calc scratch cache, not user input) is deliberately
EXCLUDED from the save and reset to {} on load - it is recomputed from the saved
inputs, not itself an input, keeping saved files smaller and avoiding any risk of
non-JSON-safe cached values (e.g. numpy scalars from pricing) breaking serialization.
"""
from __future__ import annotations

import json
from dataclasses import is_dataclass, fields as dc_fields
from datetime import date
from typing import Any, Dict, Type
import logging

_log = logging.getLogger(__name__)

SAVE_FORMAT_VERSION = 1


def _build_class_registry() -> Dict[str, Type]:
    """Every dataclass that can appear anywhere in a SchemeState object graph, keyed by
    class name. Built by introspecting the live product registry + benefit_details module
    rather than hand-listing every product's Category class name, so a new product added
    to products.PRODUCTS is automatically covered with zero changes needed here.

    Failures are logged, never swallowed: a product whose new() raises is reported and
    skipped (a save containing it then fails with the existing 'unknown class' error), and
    two different classes sharing one name are reported (the later one still wins, as
    before, so existing saves keep loading identically)."""
    import products
    import benefits.benefit_details as BD
    from core.app_state import SchemeState
    from core.categories import CategorySet, Category
    from core.quote import Quote
    from core.models import SchemeInputs
    from core.selection import Selection
    from benefits.premium_refund import PremiumRefund
    from rules.member_data import MemberRow
    from orb_details import OrbProductDetail, OrbAgeBand, OrbFlexCategory  # ORB PATCH 2026-10-02

    registry: Dict[str, Type] = {}

    def _register(cls, source):
        if not is_dataclass(cls):
            return
        previous = registry.get(cls.__name__)
        if previous is not None and previous is not cls:
            _log.error("Save-format class name collision: %r from %s (%s) replaces %s",
                       cls.__name__, source, cls.__module__, previous.__module__)
        registry[cls.__name__] = cls

    for cls in (SchemeState, CategorySet, Category, Quote, SchemeInputs, Selection,
                PremiumRefund, MemberRow):
        _register(cls, "core")

    # Every product's own Category dataclass, discovered via Product.new() rather than
    # hand-listed - automatically covers every current and future product.
    for p in products.PRODUCTS:
        code = getattr(p, "code", repr(p))
        try:
            cls = type(p.new())
        except Exception:  # one broken product must not stop every other save from loading
            _log.exception("Product %s: new() failed; its category class is not registered "
                           "for save/load", code)
            continue
        _register(cls, f"product {code}")

    # Rich benefit_details classes + their nested dataclasses.
    for cls in (BD.GIPTIPBenefit, BD.PeriodDef, BD.BenefitLayer, BD.HCCWaiver,
                BD.ExtFCBenefit, BD.AgeBand,
                OrbProductDetail, OrbAgeBand, OrbFlexCategory):  # ORB PATCH 2026-10-02
        _register(cls, "benefit_details/orb_details")

    return registry


_SENTINEL_DATE = "__date__"
_SENTINEL_SET = "__set__"
_SENTINEL_DICT = "__dict__"
_SENTINEL_DATACLASS = "__dataclass__"

# Fields that are pure pricing-calc scratch/cache state, not user input - excluded from
# save and reset to a fresh empty value on load.
_TRANSIENT_FIELDS = {
    ("MemberRow", "computed"): dict,
}


def _ser(value: Any) -> Any:
    if value is None or isinstance(value, (str, int, float, bool)):
        return value
    if isinstance(value, date):
        return {_SENTINEL_DATE: value.isoformat()}
    if isinstance(value, set):
        return {_SENTINEL_SET: sorted((_ser(v) for v in value), key=lambda x: (str(type(x)), x))}
    if isinstance(value, dict):
        return {_SENTINEL_DICT: [[_ser(k), _ser(v)] for k, v in value.items()]}
    if isinstance(value, list):
        return [_ser(v) for v in value]
    if is_dataclass(value):
        cls_name = type(value).__name__
        out_fields = {}
        for f in dc_fields(value):
            if (cls_name, f.name) in _TRANSIENT_FIELDS:
                continue   # excluded transient field - never written
            out_fields[f.name] = _ser(getattr(value, f.name))
        return {_SENTINEL_DATACLASS: cls_name, "fields": out_fields}
    raise TypeError(f"state_persistence: don't know how to serialize {type(value)!r} ({value!r})")


def _deser(value: Any, registry: Dict[str, Type]) -> Any:
    if value is None or isinstance(value, (str, int, float, bool)):
        return value
    if isinstance(value, list):
        return [_deser(v, registry) for v in value]
    if isinstance(value, dict):
        if _SENTINEL_DATE in value:
            try:
                return date.fromisoformat(value[_SENTINEL_DATE])
            except ValueError:
                pass
            raise ValueError("state_persistence: invalid date in saved file")
        if _SENTINEL_SET in value:
            return set(_deser(v, registry) for v in value[_SENTINEL_SET])
        if _SENTINEL_DICT in value:
            try:
                return {_deser(k, registry): _deser(v, registry) for k, v in value[_SENTINEL_DICT]}
            except (TypeError, ValueError) as error:
                error_type = type(error)
            raise error_type("state_persistence: malformed dict in saved file")
        if _SENTINEL_DATACLASS in value:
            cls_name = value[_SENTINEL_DATACLASS]
            cls = registry.get(cls_name)
            if cls is None:
                raise ValueError(
                    "state_persistence: unknown class in saved file - this "
                    "file may be from a newer/different app version. Cannot reconstruct."
                )
            kwargs = {}
            for f in dc_fields(cls):
                if (cls_name, f.name) in _TRANSIENT_FIELDS:
                    continue   # transient field was never written - leave at its dataclass default
                try:
                    present = f.name in value["fields"]
                    if present:
                        field_value = value["fields"][f.name]
                except (KeyError, TypeError) as error:
                    error_type = type(error)
                else:
                    if present:
                        kwargs[f.name] = _deser(field_value, registry)
                    continue
                raise error_type("state_persistence: malformed saved object fields")
            return cls(**kwargs)
        raise ValueError("state_persistence: malformed dict in saved file")
    raise TypeError("state_persistence: unsupported value in saved file")


def _version_label(version):
    if version is None or type(version) is bool or type(version) is float:
        return repr(version)
    if type(version) is int and -1_000_000_000 <= version <= 1_000_000_000:
        return repr(version)
    return "<invalid>"


def _load_json(text):
    try:
        return json.loads(text)
    except json.JSONDecodeError as error:
        # Preserve the decoder's position without retaining its input or exception context.
        safe_error = json.JSONDecodeError(error.msg, error.doc, error.pos)
        safe_error.doc = ""
    raise safe_error


def save_state_to_dict(state) -> dict:
    """SchemeState -> a plain JSON-safe dict (envelope + payload)."""
    return {
        "save_format_version": SAVE_FORMAT_VERSION,
        "payload": _ser(state),
    }


def load_state_from_dict(d: dict):
    """The reverse of save_state_to_dict(). Raises ValueError on a version/shape mismatch
    or an unknown class name (e.g. a save file from a future app version with a product
    this version doesn't know about)."""
    version = d.get("save_format_version")
    if version != SAVE_FORMAT_VERSION:
        raise ValueError(
            f"state_persistence: save file format version {_version_label(version)} is not supported "
            f"by this app version (expects {SAVE_FORMAT_VERSION})."
        )
    registry = _build_class_registry()
    return _deser(d["payload"], registry)


def save_state_json(state) -> str:
    return json.dumps(save_state_to_dict(state), indent=2, ensure_ascii=False)


def load_state_json(text: str):
    return load_state_from_dict(_load_json(text))


# ---------------------------------------------------------------------------------------------
# 2026-10-08 CONTAINER FORMAT (save format version 2): ONE zip file holding state.json (the state
# WITHOUT member rows) plus one parquet file per (quote, member sheet), written by
# dataio.member_store. In version-1 JSON the member rows were ~100% of the file (about 1,000 bytes
# per row); as parquet they are about 2% of that. The version-1 JSON functions above are
# untouched and still read old saves; load_state_any() opens either format.
# ---------------------------------------------------------------------------------------------
import copy as _copy
import io as _io
import stat as _stat
import zipfile as _zipfile
import zlib as _zlib
from pathlib import Path as _Path

CONTAINER_FORMAT_VERSION = 3
_ZIP_MAGIC = b"PK\x03\x04"
_STATE_ENTRY = "state.json"

# The 34 observed saves had at most 31 entries, a 0.91 MB archive, 0.95 MB
# expanded content, a 0.20 MB member and an 8.52:1 ratio. Leave substantial headroom.
MAX_SAVE_ARCHIVE_BYTES = 10 * 1024 * 1024
MAX_SAVE_ENTRIES = 256
MAX_SAVE_MEMBER_BYTES = 5 * 1024 * 1024
MAX_SAVE_EXPANDED_BYTES = 25 * 1024 * 1024
MAX_SAVE_COMPRESSION_RATIO = 200
_READ_CHUNK_BYTES = 64 * 1024
_ZIP_READ_ERRORS = (_zipfile.BadZipFile, EOFError, RuntimeError, NotImplementedError,
                    OSError, _zlib.error)
if _zipfile.lzma is not None:
    _ZIP_READ_ERRORS += (_zipfile.lzma.LZMAError,)


def is_container(data) -> bool:
    """True if `data` (bytes) starts like a zip file, i.e. is a version-2 container."""
    return bytes(data[:4]) in (_ZIP_MAGIC, b"PK\x05\x06")



# ---------------------------------------------------------------------------------------------
# Version-3 container layout (save_state_bytes / load_state_bytes)
#
#   state.json                          envelope: version, payload (state WITHOUT member rows
#                                       or bulky lineage), members index
#   lineage/index.json                  lineage index (schema 1)
#   members/q<quote>_s<sheet>.parquet   operational member sheets      (ZIP_STORED)
#   lineage/initial/<source>.parquet    one immutable Initial per source dataset (ZIP_STORED)
#   lineage/changes/q<quote>.parquet    sparse change events per quote (ZIP_STORED)
#
# 2026-10-29 audit S5: the two former 272/369-line functions were split into one helper per
# container section. The byte layout, entry order, error types and error messages are
# unchanged (verified against the previous implementation before promotion).
# ---------------------------------------------------------------------------------------------
_LINEAGE_INDEX_ENTRY = "lineage/index.json"
_LINEAGE_SCHEMA_VERSION = 1
_SUPPORTED_CONTAINER_VERSIONS = (2, 3)

# Identity/status keys copied verbatim between Quote.member_lineage, the state.json shell and
# the lineage index. Order matters: it fixes the key order of the JSON written to disk.
_LINEAGE_ID_KEYS = (
    "source_dataset_id",
    "quote_dataset_id",
    "derived_from_dataset_id",
    "lineage_status",
    "created_at",
)


def _lineage_ids(lineage) -> dict:
    return {key: lineage.get(key) for key in _LINEAGE_ID_KEYS}


# ── save ─────────────────────────────────────────────────────────────────────

def _verify_quote_before_save(qi: int, q):
    """Ensure lineage exists, capture the durable Final snapshot and verify it plus the event
    stream. Returns the quote's lineage dict.

    Raises:
        ValueError: Final snapshot or event stream fails verification.
    """
    from core.member_lineage import (
        capture_final_snapshot,
        ensure_quote_lineage,
        verify_change_events,
        verify_final_snapshot,
    )

    lineage = ensure_quote_lineage(q)
    # The current complete quote.members book is the operational Final dataset persisted
    # under members/*.parquet.
    capture_final_snapshot(q, capture_reason="durable_save")
    if not verify_final_snapshot(q):
        raise ValueError(
            "state_persistence: quote %d Final snapshot "
            "failed verification before save" % qi
        )
    if not verify_change_events(q):
        raise ValueError(
            "state_persistence: quote %d has an invalid "
            "member-lineage event stream" % qi
        )
    return lineage


def _quote_shell(q, lineage):
    """Shallow copy of `q` for state.json: no member rows, and only the lineage identity -
    bulky Initial/change content lives in external container entries."""
    qshell = _copy.copy(q)
    qshell.members = {}
    qshell.member_lineage = {
        "schema_version": lineage.get("schema_version"),
        **_lineage_ids(lineage),
        "initial_snapshot": None,
        "changes": [],
        "final_snapshot": lineage.get("final_snapshot"),
    }
    return qshell


def _add_member_sheets(qi: int, q, blobs: dict, member_index: list) -> None:
    """Add one members/q<qi>_s<si>.parquet entry per sheet (in sheet order).

    Raises:
        TypeError: a sheet holds something other than MemberRow.
    """
    from dataio.member_store import rows_to_parquet_bytes
    from rules.member_data import MemberRow

    for si, (sheet, rows) in enumerate(q.members.items()):
        for r in rows:
            if not isinstance(r, MemberRow):
                raise TypeError(
                    "state_persistence: quote %d sheet %r holds %s, "
                    "expected MemberRow" % (qi, sheet, type(r).__name__)
                )
        name = "members/q%d_s%d.parquet" % (qi, si)
        blobs[name] = rows_to_parquet_bytes(rows)
        member_index.append({"quote": qi, "sheet": sheet, "file": name, "rows": len(rows)})


def _add_initial_snapshot(qi: int, q, lineage, blobs: dict, lineage_index: dict,
                          seen_initial: dict):
    """Write the quote's immutable Initial once per source dataset. Returns the container path
    of the Initial for this quote, or None if it has none.

    Raises:
        ValueError: the Initial fails hash verification, or two quotes sharing a source
            dataset carry different Initial hashes.
    """
    from core.member_lineage import verify_initial_snapshot
    from dataio.lineage_store import initial_records_to_parquet_bytes

    initial = lineage.get("initial_snapshot")
    if initial is None:
        return None
    if not verify_initial_snapshot(q):
        raise ValueError(
            "state_persistence: quote %d Initial snapshot "
            "failed hash verification" % qi
        )
    source_dataset_id = lineage["source_dataset_id"]
    existing = seen_initial.get(source_dataset_id)
    if existing is not None:
        if existing["hash"] != initial.get("initial_hash"):
            raise ValueError(
                "state_persistence: source dataset %r has "
                "conflicting Initial hashes" % source_dataset_id
            )
        return existing["file"]

    initial_ref = "lineage/initial/%s.parquet" % source_dataset_id
    blobs[initial_ref] = initial_records_to_parquet_bytes(initial.get("rows") or [])
    initial_meta = {key: value for key, value in initial.items() if key != "rows"}
    initial_meta["file"] = initial_ref
    lineage_index["initial_datasets"].append(initial_meta)
    seen_initial[source_dataset_id] = {"hash": initial.get("initial_hash"), "file": initial_ref}
    return initial_ref


def _add_change_events(qi: int, lineage, blobs: dict) -> str:
    """Write the quote's sparse change events. Returns the container path."""
    from dataio.lineage_store import changes_to_parquet_bytes

    change_file = "lineage/changes/q%d.parquet" % qi
    blobs[change_file] = changes_to_parquet_bytes(lineage.get("changes") or [])
    return change_file


def _quote_lineage_entry(qi: int, lineage, initial_ref, change_file: str) -> dict:
    return {
        "quote": qi,
        **_lineage_ids(lineage),
        "initial_file": initial_ref,
        "changes_file": change_file,
        "change_count": len(lineage.get("changes") or []),
        "final_snapshot": lineage.get("final_snapshot"),
    }


def _write_container(envelope: dict, lineage_index: dict, blobs: dict) -> bytes:
    """Zip layout: state.json and lineage/index.json deflated first, then every parquet blob
    stored uncompressed, in insertion order."""
    text = json.dumps(envelope, ensure_ascii=False)
    lineage_text = json.dumps(lineage_index, ensure_ascii=False)
    buf = _io.BytesIO()
    with _zipfile.ZipFile(buf, "w") as z:
        z.writestr(_STATE_ENTRY, text.encode("utf-8"), compress_type=_zipfile.ZIP_DEFLATED)
        z.writestr(_LINEAGE_INDEX_ENTRY, lineage_text.encode("utf-8"),
                   compress_type=_zipfile.ZIP_DEFLATED)
        for name, blob in blobs.items():
            z.writestr(name, blob, compress_type=_zipfile.ZIP_STORED)
    return buf.getvalue()


def save_state_bytes(state) -> bytes:
    """
    SchemeState -> version-3 .ttsave container (layout above).

    Current operational member sheets go under members/. Member lineage is externalised
    from state.json: lineage/index.json, lineage/initial/<source_dataset_id>.parquet and
    lineage/changes/q<quote>.parquet. Initial member data is written once per unique
    source_dataset_id, so quote branches reference one immutable source snapshot rather
    than duplicating it.

    The supplied state's structure is not altered; each quote's lineage receives a fresh
    durable Final snapshot (capture_final_snapshot), as before.

    Raises:
        ValueError: lineage verification fails, or Initial hashes conflict.
        TypeError: a member sheet holds a non-MemberRow, or a value cannot be serialised.
    """
    shell = _copy.copy(state)
    shell.quotes = []
    member_index = []
    blobs = {}
    lineage_index = {
        "schema_version": _LINEAGE_SCHEMA_VERSION,
        "initial_datasets": [],
        "quote_lineage": [],
    }
    seen_initial = {}

    for qi, q in enumerate(state.quotes):
        lineage = _verify_quote_before_save(qi, q)
        shell.quotes.append(_quote_shell(q, lineage))
        _add_member_sheets(qi, q, blobs, member_index)
        initial_ref = _add_initial_snapshot(qi, q, lineage, blobs, lineage_index, seen_initial)
        change_file = _add_change_events(qi, lineage, blobs)
        lineage_index["quote_lineage"].append(
            _quote_lineage_entry(qi, lineage, initial_ref, change_file))

    envelope = {
        "save_format_version": CONTAINER_FORMAT_VERSION,
        "payload": _ser(shell),
        "members": member_index,
    }
    return _write_container(envelope, lineage_index, blobs)


# ── load ─────────────────────────────────────────────────────────────────────

def _validate_container_entries(z) -> None:
    infos = z.infolist()
    if len(infos) > MAX_SAVE_ENTRIES:
        raise ValueError("save container has too many entries")
    total = 0
    paths = {}
    for info in infos:
        name = info.filename
        parts = name.rstrip("/").split("/")
        if (info.orig_filename != name or not name or "\\" in name
                or any(part in ("", ".", "..") or ":" in part for part in parts)):
            raise ValueError("save container has an unsafe member name")
        key = "/".join(parts)
        if key in paths:
            raise ValueError("save container has duplicate member names")
        paths[key] = info.is_dir()
        if info.flag_bits & 0x41:
            raise ValueError("save container has an encrypted member")
        mode = _stat.S_IFMT(info.external_attr >> 16) if info.create_system == 3 else 0
        if mode not in (0, _stat.S_IFREG, _stat.S_IFDIR) or (
                mode == _stat.S_IFDIR and not info.is_dir()) or (
                mode == _stat.S_IFREG and info.is_dir()):
            raise ValueError("save container has an unsupported member type")
        if info.compress_type not in (_zipfile.ZIP_STORED, _zipfile.ZIP_DEFLATED,
                                       _zipfile.ZIP_BZIP2, _zipfile.ZIP_LZMA):
            raise ValueError("save container has an unsupported compression method")
        if info.is_dir() and info.file_size:
            raise ValueError("save container has an unsupported directory member")
        if info.file_size > MAX_SAVE_MEMBER_BYTES:
            raise ValueError("save container member too large")
        total += info.file_size
        if total > MAX_SAVE_EXPANDED_BYTES:
            raise ValueError("save container expands beyond the allowed size")
        if info.file_size and (not info.compress_size or
                info.file_size > MAX_SAVE_COMPRESSION_RATIO * info.compress_size):
            raise ValueError("save container member compression ratio is too high")
    for name in paths:
        parts = name.split("/")
        if any("/".join(parts[:i]) in paths and not paths["/".join(parts[:i])]
               for i in range(1, len(parts))):
            raise ValueError("save container has conflicting member names")


class _BoundedContainer:
    def __init__(self, archive):
        self.archive = archive
        self.total_read = 0
        self.contents = {}

    def read(self, name):
        if name in self.contents:
            return self.contents[name]
        info = self.archive.getinfo(name)
        result = bytearray()
        with self.archive.open(info) as member:
            while True:
                allowance = min(MAX_SAVE_MEMBER_BYTES - len(result),
                                MAX_SAVE_EXPANDED_BYTES - self.total_read)
                chunk = member.read(min(_READ_CHUNK_BYTES, allowance + 1))
                if not chunk:
                    break
                result.extend(chunk)
                self.total_read += len(chunk)
                if len(result) > MAX_SAVE_MEMBER_BYTES:
                    raise ValueError("save container member too large")
                if self.total_read > MAX_SAVE_EXPANDED_BYTES:
                    raise ValueError("save container expands beyond the allowed size")
        if len(result) != info.file_size:
            raise ValueError("save container member size does not match its metadata")
        self.contents[name] = bytes(result)
        return self.contents[name]

    def close(self):
        self.archive.close()


def _open_container(data: bytes):
    """(zipfile, state.json envelope).

    Raises:
        ValueError: not a zip, no state.json, or state.json is not JSON.
    """
    if len(data) > MAX_SAVE_ARCHIVE_BYTES:
        raise ValueError("state_persistence: save file too large")
    z = None
    try:
        archive = _zipfile.ZipFile(_io.BytesIO(data))
        z = _BoundedContainer(archive)
        _validate_container_entries(archive)
        for info in archive.infolist():
            z.read(info.filename)
        env = _load_json(z.read(_STATE_ENTRY).decode("utf-8"))
    except (KeyError, ValueError, *_ZIP_READ_ERRORS) as e:
        if z is not None:
            z.close()
        raise ValueError(
            "state_persistence: not a readable save container "
            "(%s: %s)" % (type(e).__name__, e)
        ) from e
    return z, env


def _container_version(env) -> int:
    version = env.get("save_format_version")
    if version not in _SUPPORTED_CONTAINER_VERSIONS:
        raise ValueError(
            "state_persistence: container format version %s "
            "is not supported by this app "
            "(supports versions 2 and 3)." % _version_label(version)
        )
    return version


def _member_entry_field(entry, field):
    try:
        return entry[field]
    except (KeyError, TypeError):
        pass
    raise ValueError("state_persistence: invalid member entry field '%s'" % field)


def _restore_member_sheets(z, env, state) -> None:
    """Attach each member sheet, reporting failures without entry data or paths."""
    from dataio.member_store import rows_from_parquet_bytes

    for ent in env.get("members", []):
        try:
            data = z.read(_member_entry_field(ent, "file"))
        except (KeyError, TypeError, _zipfile.BadZipFile):
            pass
        else:
            rows = rows_from_parquet_bytes(data)
            if len(rows) != _member_entry_field(ent, "rows"):
                raise ValueError("state_persistence: member row-count mismatch")
            try:
                state.quotes[_member_entry_field(ent, "quote")].members[
                    _member_entry_field(ent, "sheet")] = rows
            except (KeyError, IndexError, TypeError):
                pass
            else:
                continue
            raise ValueError("state_persistence: invalid member entry")
        raise ValueError("state_persistence: missing or unreadable member data")


def _establish_legacy_baseline(state) -> None:
    """Version 2 had no lineage: give every substantive row a stable identity and capture the
    master sheet as a truthful legacy Initial. Product sheets are NOT claimed to derive from
    the master, because v2 cannot prove those historical relationships."""
    from core.member_lineage import (
        ROW_ORIGIN_LEGACY_BASELINE,
        capture_initial_snapshot,
        ensure_member_identities,
        ensure_quote_lineage,
    )
    from rules.member_data import MASTER_SHEET

    for q in state.quotes:
        lineage = ensure_quote_lineage(q)
        lineage["lineage_status"] = "legacy_baseline"
        for rows in q.members.values():
            ensure_member_identities(rows, row_origin=ROW_ORIGIN_LEGACY_BASELINE)
        master = q.members.get(MASTER_SHEET, [])
        if lineage.get("initial_snapshot") is None and any(not row.is_blank() for row in master):
            capture_initial_snapshot(q, master, source_name=None, source_type="legacy_v2_save")
            lineage["lineage_status"] = "legacy_baseline"


def _read_lineage_index(z) -> dict:
    """lineage/index.json of a version-3 container.

    Raises:
        ValueError: missing/unparseable index, or an unsupported lineage schema.
    """
    try:
        lineage_index = json.loads(z.read(_LINEAGE_INDEX_ENTRY).decode("utf-8"))
    except (KeyError, ValueError):
        raise ValueError("state_persistence: unreadable lineage index") from None
    _validate_lineage_index(lineage_index)
    return lineage_index


def _require_lineage_string(entry, field, scope):
    if not isinstance(entry.get(field), str):
        raise ValueError("state_persistence: invalid %s field '%s': expected string" % (scope, field))
    return entry[field]


def _validate_lineage_index(index):
    if not isinstance(index, dict):
        raise ValueError("state_persistence: invalid lineage index: expected object")
    if type(index.get("schema_version")) is not int or index["schema_version"] != _LINEAGE_SCHEMA_VERSION:
        raise ValueError(
            "state_persistence: invalid lineage index schema_version; supported version is %d"
            % _LINEAGE_SCHEMA_VERSION
        )
    for key in ("initial_datasets", "quote_lineage"):
        if not isinstance(index.get(key), list):
            raise ValueError("state_persistence: invalid lineage index field '%s': expected array" % key)
    referenced = set()
    for entry in index["quote_lineage"]:
        if not isinstance(entry, dict):
            raise ValueError("state_persistence: invalid quote lineage entry: expected object")
        try:
            int(entry["quote"])
        except (KeyError, TypeError, ValueError, OverflowError):
            raise ValueError("state_persistence: invalid quote lineage field 'quote': expected integer") from None
        _require_lineage_string(entry, "changes_file", "quote lineage")
        initial_file = entry.get("initial_file")
        if initial_file:
            if not isinstance(initial_file, str):
                raise ValueError("state_persistence: invalid quote lineage field 'initial_file': expected string")
            referenced.add(initial_file)
    initial_by_file = {}
    for entry in index["initial_datasets"]:
        if not isinstance(entry, dict):
            raise ValueError("state_persistence: invalid initial dataset entry: expected object")
        file = _require_lineage_string(entry, "file", "initial dataset")
        initial_by_file[file] = entry
    for file, entry in initial_by_file.items():
        if file in referenced:
            _require_lineage_string(entry, "initial_hash", "initial dataset")


def _load_initial_snapshot(z, initial_ref: str, initial_meta_by_file: dict, initial_cache: dict):
    """A private copy of the Initial stored at `initial_ref`. Each unique Initial is read and
    hash-checked once per load; quotes sharing it each receive a deep copy.

    Raises:
        ValueError: metadata missing or the stored hash does not match the content.
        KeyError: the entry is missing from the container.
    """
    from dataio.lineage_store import (
        initial_hash_from_parquet_bytes,
        initial_records_from_parquet_bytes,
    )

    if initial_ref not in initial_cache:
        blob = z.read(initial_ref)
        records = initial_records_from_parquet_bytes(blob)
        actual_hash = initial_hash_from_parquet_bytes(blob)
        meta = initial_meta_by_file.get(initial_ref)
        if meta is None:
            raise ValueError("missing Initial metadata for %r" % initial_ref)
        if actual_hash != meta.get("initial_hash"):
            raise ValueError("Initial hash mismatch for %r" % initial_ref)
        snapshot = {key: value for key, value in meta.items() if key != "file"}
        snapshot["rows"] = records
        initial_cache[initial_ref] = snapshot
    return _copy.deepcopy(initial_cache[initial_ref])


def _read_change_events(z, entry) -> list:
    from dataio.lineage_store import changes_from_parquet_bytes

    changes = changes_from_parquet_bytes(z.read(entry["changes_file"]))
    expected_count = int(entry.get("change_count", len(changes)))
    if len(changes) != expected_count:
        raise ValueError(
            "change file %r has %d events, expected %d"
            % (entry["changes_file"], len(changes), expected_count)
        )
    return changes


def _verify_restored_lineage(q, qi: int, initial_snapshot) -> None:
    from core.member_lineage import (
        verify_change_events,
        verify_final_snapshot,
        verify_initial_snapshot,
    )

    if initial_snapshot is not None and not verify_initial_snapshot(q):
        raise ValueError("Initial snapshot integrity failed after restore for quote %d" % qi)
    if not verify_change_events(q):
        raise ValueError("change-event integrity failed after restore for quote %d" % qi)
    if q.member_lineage.get("final_snapshot") is not None and not verify_final_snapshot(q):
        raise ValueError("Final member-book integrity failed after restore for quote %d" % qi)


def _restore_quote_lineage(z, entry, state, initial_meta_by_file: dict, initial_cache: dict) -> None:
    """Rebuild one quote's member_lineage from its index entry and verify it."""
    qi = int(entry["quote"])
    q = state.quotes[qi]
    initial_ref = entry.get("initial_file")
    initial_snapshot = None
    if initial_ref:
        initial_snapshot = _load_initial_snapshot(z, initial_ref, initial_meta_by_file, initial_cache)
    changes = _read_change_events(z, entry)
    q.member_lineage = {
        "schema_version": 1,
        **_lineage_ids(entry),
        "initial_snapshot": initial_snapshot,
        "changes": changes,
        "final_snapshot": entry.get("final_snapshot"),
    }
    _verify_restored_lineage(q, qi, initial_snapshot)


def _restore_v3_lineage(z, state) -> None:
    """Restore and verify every quote's lineage from a version-3 container.

    Raises:
        ValueError: unreadable index, or any damaged lineage entry.
    """
    lineage_index = _read_lineage_index(z)
    initial_meta_by_file = {ent["file"]: ent for ent in lineage_index.get("initial_datasets", [])}
    initial_cache = {}
    for entry in lineage_index.get("quote_lineage", []):
        try:
            _restore_quote_lineage(z, entry, state, initial_meta_by_file, initial_cache)
        except (KeyError, IndexError, TypeError, ValueError, _zipfile.BadZipFile) as e:
            reason = (": change-event integrity failed"
                      if str(e).startswith("change-event integrity failed after restore") else "")
            raise ValueError("state_persistence: damaged version-3 lineage entry" + reason) from None


def load_state_bytes(data: bytes):
    """
    Load a version-2 or version-3 .ttsave container.

    v3: restores full lineage from the external lineage entries and verifies it.
    v2: loads the historical member state exactly as before, then establishes a truthful
        legacy baseline. Historical corrections are not invented.

    Raises:
        ValueError: unreadable/damaged container, unsupported version, unknown class, or a
            lineage integrity failure. Wrapped errors keep the original as __cause__.
    """
    z, env = _open_container(data)
    try:
        version = _container_version(env)
        state = _deser(env["payload"], _build_class_registry())
        _restore_member_sheets(z, env, state)
        if version == 2:
            _establish_legacy_baseline(state)
        else:
            _restore_v3_lineage(z, state)
        return state
    except _ZIP_READ_ERRORS as e:
        raise ValueError("state_persistence: damaged save container") from e
    finally:
        z.close()



def load_state_any(data: bytes):
    """Open either format: a version-2 container, or a version-1 JSON save (as bytes)."""
    if is_container(data):
        return load_state_bytes(data)
    return load_state_json(bytes(data).decode("utf-8"))


def load_state_file(path):
    """Load a save without reading an oversized file into memory."""
    path = _Path(path)
    if path.stat().st_size > MAX_SAVE_ARCHIVE_BYTES:
        raise ValueError("state_persistence: save file too large")
    with path.open("rb") as stream:
        data = stream.read(MAX_SAVE_ARCHIVE_BYTES + 1)
    if len(data) > MAX_SAVE_ARCHIVE_BYTES:
        raise ValueError("state_persistence: save file too large")
    return load_state_any(data)
# built-by: statezip
