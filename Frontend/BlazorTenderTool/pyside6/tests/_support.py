"""
tests/_support.py
-----------------
Shared helpers for the Tender Tool test suite. Standard library only: the suite runs with
plain `python tests/run_tests.py`, and every test module is also pytest-compatible.

Importing this module ISOLATES the process before any app module reads its settings:
TENDERTOOL_HOME -> a throw-away folder, LAN audit copy off, Qt offscreen. A test can
therefore never write to %LOCALAPPDATA%\\TenderTool or to the J: Autosave Audit folder.

Golden ("characterisation") files pin today's behaviour so a refactor can prove it changed
nothing. The shared synthetic save fixture is in shared/test-fixtures; JSON baselines remain
in tests/golden. They are generated ONLY from synthetic data (build_sample_state).
"""
from __future__ import annotations

import atexit
import contextlib
import dataclasses
import datetime as _dt
import decimal
import enum
import io
import json
import logging
import math
import os
import random
import shutil
import sys
import tempfile
import unittest
from pathlib import Path
from typing import Any, Dict, Iterable, Iterator, List, Optional, Set

PYTHON_APP_ROOT = Path(__file__).resolve().parents[1]
REPOSITORY_ROOT = PYTHON_APP_ROOT.parent
SHARED_ROOT = REPOSITORY_ROOT / "shared"
if str(PYTHON_APP_ROOT) not in sys.path:
    sys.path.insert(0, str(PYTHON_APP_ROOT))

GOLDEN_DIR = PYTHON_APP_ROOT / "tests" / "golden"
GOLDEN_STATE = SHARED_ROOT / "test-fixtures" / "sample_state.ttgolden"
UPDATE_GOLDEN = os.environ.get("TT_UPDATE_GOLDEN") == "1"
REBUILD_SAMPLE = os.environ.get("TT_REBUILD_SAMPLE") == "1"
FIXED_DATE = _dt.date(2026, 3, 1)
REL_TOL = 1e-12
ABS_TOL = 1e-9
_MAX_DIFFS = 25


def _isolate() -> Path:
    """Point the app at a throw-away home unless the runner already did."""
    os.environ["TENDERTOOL_LAN_AUDIT_DIR"] = "off"
    os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
    if os.environ.get("TT_TEST_ISOLATED") == "1" and os.environ.get("TENDERTOOL_HOME"):
        return Path(os.environ["TENDERTOOL_HOME"])
    home = Path(tempfile.mkdtemp(prefix="tt_test_home_"))
    os.environ["TENDERTOOL_HOME"] = str(home)
    os.environ["TT_TEST_ISOLATED"] = "1"
    atexit.register(shutil.rmtree, str(home), True)
    return home


HOME = _isolate()


class Skip(unittest.SkipTest):
    """Raised to skip a test (honoured by run_tests.py and by pytest)."""


def scratch_dir(prefix: str = "tt_scratch_") -> Path:
    """A fresh folder inside the isolated home."""
    return Path(tempfile.mkdtemp(prefix=prefix, dir=str(HOME)))


def user_dir(prefix: str = "tt_userdocs_") -> Path:
    """A fresh folder OUTSIDE the isolated app home, standing in for the user's Documents
    (the app home itself is a protected folder for save dialogs)."""
    folder = Path(tempfile.mkdtemp(prefix=prefix))
    atexit.register(shutil.rmtree, str(folder), True)
    return folder


def user_dir(prefix: str = "tt_userdocs_") -> Path:
    """A fresh folder OUTSIDE the isolated app home, standing in for the user's Documents
    (the app home itself is a protected folder for save dialogs)."""
    folder = Path(tempfile.mkdtemp(prefix=prefix))
    atexit.register(shutil.rmtree, str(folder), True)
    return folder


def qt_app():
    """The QApplication for this process (offscreen); skips the test if PySide6 is missing."""
    try:
        from PySide6.QtWidgets import QApplication
    except ImportError as exc:
        raise Skip(f"PySide6 unavailable: {exc}") from exc
    return QApplication.instance() or QApplication([])


@contextlib.contextmanager
def capture_logs(level: int = logging.DEBUG) -> Iterator[List[logging.LogRecord]]:
    """Collect every log record emitted inside the block."""
    records: List[logging.LogRecord] = []

    class _Handler(logging.Handler):
        def emit(self, record: logging.LogRecord) -> None:
            records.append(record)

    handler = _Handler(level)
    root = logging.getLogger()
    previous = root.level
    root.addHandler(handler)
    root.setLevel(level)
    try:
        yield records
    finally:
        root.removeHandler(handler)
        root.setLevel(previous)


# ── JSON-able snapshots ──────────────────────────────────────────────────────

def _key(k: Any) -> str:
    return k if isinstance(k, str) else f"{type(k).__name__}:{k!r}"


def to_jsonable(obj: Any, _depth: int = 0) -> Any:
    """Deterministic, type-preserving JSON form of an app object graph."""
    if _depth > 80:
        return "<max depth>"
    if obj is None or isinstance(obj, (bool, int, str)):
        return obj
    if isinstance(obj, float):
        if math.isnan(obj):
            return {"__float__": "nan"}
        if math.isinf(obj):
            return {"__float__": "inf" if obj > 0 else "-inf"}
        return obj
    if isinstance(obj, decimal.Decimal):
        return {"__decimal__": str(obj)}
    if isinstance(obj, _dt.datetime):
        return {"__datetime__": obj.isoformat()}
    if isinstance(obj, _dt.date):
        return {"__date__": obj.isoformat()}
    if isinstance(obj, (_dt.time, _dt.timedelta)):
        return {"__" + type(obj).__name__ + "__": str(obj)}
    if isinstance(obj, enum.Enum):
        return {"__enum__": f"{type(obj).__name__}.{obj.name}"}
    if isinstance(obj, Path):
        return {"__path__": obj.as_posix()}
    if isinstance(obj, (bytes, bytearray)):
        import hashlib
        return {"__bytes__": hashlib.sha256(bytes(obj)).hexdigest(), "len": len(obj)}
    if dataclasses.is_dataclass(obj) and not isinstance(obj, type):
        out: Dict[str, Any] = {"__class__": type(obj).__name__}
        for f in dataclasses.fields(obj):
            out[f.name] = to_jsonable(getattr(obj, f.name), _depth + 1)
        return out
    if isinstance(obj, dict):
        return {_key(k): to_jsonable(v, _depth + 1) for k, v in obj.items()}
    if isinstance(obj, (set, frozenset)):
        items = [to_jsonable(v, _depth + 1) for v in obj]
        return {"__set__": sorted(items, key=lambda v: json.dumps(v, sort_keys=True, default=str))}
    if isinstance(obj, (list, tuple)):
        return [to_jsonable(v, _depth + 1) for v in obj]
    if hasattr(obj, "to_dicts"):
        return {"__frame__": to_jsonable(obj.to_dicts(), _depth + 1)}
    if hasattr(obj, "__dict__"):
        out = {"__class__": type(obj).__name__}
        for k, v in sorted(vars(obj).items()):
            if not k.startswith("_"):
                out[k] = to_jsonable(v, _depth + 1)
        return out
    return {"__repr__": repr(obj)}


def canonical(value: Any) -> str:
    return json.dumps(to_jsonable(value), indent=1, sort_keys=True, ensure_ascii=False) + "\n"


# ── Golden files ─────────────────────────────────────────────────────────────

def golden_path(name: str) -> Path:
    return GOLDEN_DIR / f"{name}.json"


def write_golden(name: str, value: Any) -> Path:
    GOLDEN_DIR.mkdir(parents=True, exist_ok=True)
    path = golden_path(name)
    with open(path, "w", encoding="utf-8", newline="\n") as fh:
        fh.write(canonical(value))
    return path


def read_golden(name: str) -> Any:
    path = golden_path(name)
    if not path.exists():
        raise AssertionError(f"golden file {path.name} is missing - generate it with: "
                             "python tests/run_tests.py --update-golden")
    return json.loads(path.read_text(encoding="utf-8"))


def _is_num(v: Any) -> bool:
    return isinstance(v, (int, float)) and not isinstance(v, bool)


def _short(v: Any) -> str:
    text = json.dumps(v, sort_keys=True, ensure_ascii=False, default=str)
    return text if len(text) <= 120 else text[:117] + "..."


def _diffs(e: Any, a: Any, path: str, out: List[str]) -> None:
    if len(out) >= _MAX_DIFFS:
        return
    if isinstance(e, dict) and isinstance(a, dict):
        for k in sorted(set(e) | set(a)):
            if k not in a:
                out.append(f"{path}/{k}: missing (golden {_short(e[k])})")
            elif k not in e:
                out.append(f"{path}/{k}: unexpected {_short(a[k])}")
            else:
                _diffs(e[k], a[k], f"{path}/{k}", out)
            if len(out) >= _MAX_DIFFS:
                return
    elif isinstance(e, list) and isinstance(a, list):
        if len(e) != len(a):
            out.append(f"{path}: length {len(e)} -> {len(a)}")
        for i, (x, y) in enumerate(zip(e, a)):
            _diffs(x, y, f"{path}[{i}]", out)
    elif _is_num(e) and _is_num(a):
        if not math.isclose(e, a, rel_tol=REL_TOL, abs_tol=ABS_TOL):
            out.append(f"{path}: {e!r} -> {a!r}")
    elif e != a:
        out.append(f"{path}: {_short(e)} -> {_short(a)}")


def assert_matches(expected: Any, actual: Any, what: str) -> None:
    """Structural comparison of two JSON-able values (floats within REL_TOL/ABS_TOL)."""
    diffs: List[str] = []
    _diffs(expected, actual, "", diffs)
    if diffs:
        more = " (first %d shown)" % _MAX_DIFFS if len(diffs) >= _MAX_DIFFS else ""
        raise AssertionError(f"{what} differs from golden{more}:\n  " + "\n  ".join(diffs))


def check_golden(name: str, value: Any) -> None:
    """Compare `value` with tests/golden/<name>.json (or write it under --update-golden)."""
    if UPDATE_GOLDEN:
        write_golden(name, value)
        return
    actual = json.loads(canonical(value))
    try:
        assert_matches(read_golden(name), actual, name)
    except AssertionError:
        artifacts = Path(os.environ.get("TT_TEST_ARTIFACTS") or tempfile.gettempdir())
        artifacts.mkdir(parents=True, exist_ok=True)
        dump = artifacts / f"{name}.actual.json"
        dump.write_text(canonical(value), encoding="utf-8")
        print(f"actual written to {dump}")
        raise


# ── Synthetic fixture (golden generation only) ───────────────────────────────

_FIRST_NAMES = ("Alex", "Bongani", "Carla", "Dineo", "Ethan", "Fatima", "Gugu", "Hendrik",
                "Ilse", "Jabu", "Karabo", "Lerato", "Musa", "Naledi", "Owen", "Palesa")


def _freeze_dates(obj: Any) -> None:
    """Replace any date field holding *today* with FIXED_DATE (date-independent fixtures)."""
    if obj is None or not dataclasses.is_dataclass(obj):
        return
    today = _dt.date.today()
    for f in dataclasses.fields(obj):
        value = getattr(obj, f.name)
        if isinstance(value, _dt.datetime):
            if value.date() == today:
                setattr(obj, f.name, _dt.datetime.combine(FIXED_DATE, value.time()))
        elif isinstance(value, _dt.date) and value == today:
            setattr(obj, f.name, FIXED_DATE)


def synthetic_census_values(n: int = 40, seed: int = 7) -> List[Dict[str, str]]:
    """Deterministic, obviously fake census rows as CSV-style text, with known defects."""
    rng = random.Random(seed)
    rows = []
    for i in range(n):
        dob = FIXED_DATE - _dt.timedelta(days=rng.randint(20 * 365, 63 * 365))
        rows.append({
            "name": f"Synthetic {_FIRST_NAMES[i % len(_FIRST_NAMES)]} {i + 1:03d}",
            "member_id": f"SYN{i + 1:05d}",
            "gender": "MF"[i % 2],
            "dob": dob.isoformat(),
            "salary": str(rng.randrange(60_000, 1_500_000, 500)),
            "status": "A",
            "marital_status": ("Married", "Single")[i % 3 == 0],
        })
    defects = {
        3: {"dob": ""},                                   # missing date of birth
        5: {"salary": "0"},                               # zero salary
        7: {"dob": "1935-01-01"},                         # beyond maximum age
        9: {"member_id": rows[8]["member_id"]},           # duplicate member id
        11: {"gender": "X"},                              # invalid gender
        13: {"dob": "not a date"},                        # unparseable date
        15: {"status": "DB", "date_of_disability": (FIXED_DATE - _dt.timedelta(days=200)).isoformat()},
    }
    for i, patch in defects.items():
        if i < n:
            rows[i].update(patch)
    return rows


def build_sample_state():
    """Deterministic synthetic SchemeState, built through the same code paths as a real
    tender import + census CSV import. Used ONLY to (re)generate GOLDEN_STATE."""
    from core.app_state import SchemeState
    from core.member_lineage import (OPERATION_SHEET_IMPORTED, ROW_ORIGIN_CSV_IMPORT,
                                     append_structural_event, capture_initial_snapshot,
                                     ensure_member_identity, ensure_quote_lineage)
    from dataio.importer import SAMPLE_JSON, apply_to_state, import_tender_json
    from rules.member_data import MASTER_SHEET, MemberRow, columns_for
    from ui.member_model import _set_raw

    text = SAMPLE_JSON if isinstance(SAMPLE_JSON, str) else json.dumps(SAMPLE_JSON)
    imp = import_tender_json(text)
    _freeze_dates(imp.scheme)
    state = SchemeState()
    apply_to_state(state, imp)
    _freeze_dates(getattr(state, "scheme", None))
    columns = columns_for(MASTER_SHEET)
    # Real workflow: the census is CSV-imported into the first quote, then copied to the
    # other quotes with the Members page's "Import from quote" steps (_import_from_quote).
    first = state.quotes[0]
    _freeze_dates(first.scheme)
    rows = []
    for i, values in enumerate(synthetic_census_values(seed=100)):
        m = MemberRow()
        for attr, _label, kind in columns:
            if attr is None or kind in ("ro", "calc") or attr not in values:
                continue
            _set_raw(m, attr, kind, values[attr])
        ensure_member_identity(m, row_origin=ROW_ORIGIN_CSV_IMPORT, source_row_number=i + 2)
        rows.append(m)
    ensure_quote_lineage(first)
    capture_initial_snapshot(first, rows, source_name="synthetic_census.csv", source_type="csv")
    first.members[MASTER_SHEET] = rows
    append_structural_event(
        first, operation=OPERATION_SHEET_IMPORTED, sheet_name=MASTER_SHEET,
        affected_member_row_ids=[r.member_row_id for r in rows if r.member_row_id],
        metadata={"source_name": "synthetic_census.csv", "source_type": "csv",
                  "imported_row_count": len(rows)})
    from copy import deepcopy
    from core.member_lineage import OPERATION_MEMBER_BOOK_COPIED
    for quote in state.quotes[1:]:
        _freeze_dates(quote.scheme)
        source_lineage = ensure_quote_lineage(first)
        destination_lineage = ensure_quote_lineage(quote)
        quote.members = deepcopy(first.members)
        append_structural_event(
            quote, operation=OPERATION_MEMBER_BOOK_COPIED,
            source_quote_dataset_id=source_lineage["quote_dataset_id"],
            metadata={"source_quote_name": first.name,
                      "destination_quote_dataset_id": destination_lineage["quote_dataset_id"]})
    return state


def golden_state_bytes() -> bytes:
    """Bytes of the committed synthetic save file (created on first --update-golden run)."""
    if not GOLDEN_STATE.exists() or (UPDATE_GOLDEN and REBUILD_SAMPLE):
        if not UPDATE_GOLDEN:
            raise AssertionError(f"{GOLDEN_STATE.name} is missing - generate it with: "
                                 "python tests/run_tests.py --update-golden")
        from dataio.state_persistence import save_state_bytes
        GOLDEN_DIR.mkdir(parents=True, exist_ok=True)
        GOLDEN_STATE.write_bytes(save_state_bytes(build_sample_state()))
    return GOLDEN_STATE.read_bytes()


def golden_state():
    """A FRESH SchemeState loaded from the committed synthetic save file."""
    from dataio.state_persistence import load_state_any
    return load_state_any(golden_state_bytes())


def workbook_cells(path: Path) -> Dict[str, Dict[str, Any]]:
    """{sheet: {coordinate: value}} for every non-empty cell of an .xlsx/.ctr workbook."""
    import openpyxl
    wb = openpyxl.load_workbook(io.BytesIO(Path(path).read_bytes()))
    out: Dict[str, Dict[str, Any]] = {}
    for ws in wb.worksheets:
        cells = {}
        for row in ws.iter_rows():
            for cell in row:
                if cell.value is not None:
                    cells[cell.coordinate] = to_jsonable(cell.value)
        out[ws.title] = cells
    return out


def today_markers() -> Set[str]:
    t = _dt.date.today()
    return {t.isoformat(), t.strftime("%d/%m/%Y"), t.strftime("%Y/%m/%d"), t.strftime("%d %B %Y")}


def volatile_cells(*dumps: Dict[str, Dict[str, Any]]) -> List[str]:
    """Cells that differ between repeated exports, or that contain today's date."""
    markers = today_markers()
    found: Set[str] = set()
    first = dumps[0]
    for sheet in set().union(*[set(d) for d in dumps]):
        coords = set().union(*[set(d.get(sheet, {})) for d in dumps])
        for coord in coords:
            values = [d.get(sheet, {}).get(coord) for d in dumps]
            text = json.dumps(values[0], default=str)
            if any(v != values[0] for v in values[1:]) or any(m in text for m in markers):
                found.add(f"{sheet}!{coord}")
    return sorted(found)


def apply_mask(cells: Dict[str, Dict[str, Any]], masked: Iterable[str]) -> Dict[str, Dict[str, Any]]:
    drop = set(masked)
    return {sheet: {c: v for c, v in values.items() if f"{sheet}!{c}" not in drop}
            for sheet, values in cells.items()}
