"""Save-container characterisation: the v3 .ttsave layout, the exact error raised for each
kind of damaged container, the v2 -> legacy-baseline upgrade path, plus two architectural
invariants (launcher stdlib-only under `python -I`, product registry complete).
Regenerate goldens deliberately with:  python tests/run_tests.py --update-golden -k persistence"""
import os
import sys
import _support as S

import io
import json
import copy
import random
import re
import subprocess
import tempfile
import warnings
import zipfile

_TS = re.compile(r"^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}")
_HEX = re.compile(r"(?<![0-9a-fA-F])[0-9a-fA-F]{32,64}(?![0-9a-fA-F])")


def normalise(value):
    """Mask run-time values (timestamps, generated ids/hashes) so snapshots are stable."""
    if isinstance(value, dict):
        return {k: normalise(v) for k, v in value.items()}
    if isinstance(value, list):
        return [normalise(v) for v in value]
    if isinstance(value, str):
        if _TS.match(value):
            return "<timestamp>"
        return _HEX.sub("<hex>", value)
    return value


def rezip(data, replace=None, drop=()):
    """Copy a container, replacing or dropping named entries."""
    replace = replace or {}
    src = zipfile.ZipFile(io.BytesIO(data))
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w") as dst:
        for info in src.infolist():
            if info.filename in drop:
                continue
            body = replace.get(info.filename, src.read(info))
            dst.writestr(info.filename, body, compress_type=info.compress_type)
    return buf.getvalue()


def _json_entry(data, name):
    return json.loads(zipfile.ZipFile(io.BytesIO(data)).read(name).decode("utf-8"))


def corruption_cases(data):
    """(label, corrupted bytes) for every damaged-container path in load_state_bytes."""
    env = _json_entry(data, "state.json")
    index = _json_entry(data, "lineage/index.json")
    dumps = lambda obj: json.dumps(obj, ensure_ascii=False).encode("utf-8")
    cases = [("not_a_zip", b"PK\x03\x04 definitely not a zip"),
             ("no_state_entry", rezip(data, drop=("state.json",))),
             ("state_not_json", rezip(data, {"state.json": b"{not json"})),
             ("unsupported_version", rezip(data, {"state.json": dumps({**env, "save_format_version": 9})})),
             ("missing_payload", rezip(data, {"state.json": dumps({k: v for k, v in env.items() if k != "payload"})})),
             ("no_lineage_index", rezip(data, drop=("lineage/index.json",))),
             ("lineage_schema_2", rezip(data, {"lineage/index.json": dumps({**index, "schema_version": 2})}))]
    if env.get("members"):
        first = env["members"][0]
        cases += [
            ("member_row_count", rezip(data, {"state.json": dumps(
                {**env, "members": [{**first, "rows": first["rows"] + 1}] + env["members"][1:]})})),
            ("member_file_missing", rezip(data, drop=(first["file"],))),
            ("member_quote_out_of_range", rezip(data, {"state.json": dumps(
                {**env, "members": [{**first, "quote": 99}] + env["members"][1:]})})),
        ]
    entries = index.get("quote_lineage") or []
    if entries:
        e0 = entries[0]
        cases += [
            ("change_count", rezip(data, {"lineage/index.json": dumps(
                {**index, "quote_lineage": [{**e0, "change_count": e0.get("change_count", 0) + 1}] + entries[1:]})})),
            ("change_file_missing", rezip(data, drop=(e0["changes_file"],))),
            ("lineage_quote_out_of_range", rezip(data, {"lineage/index.json": dumps(
                {**index, "quote_lineage": [{**e0, "quote": 99}] + entries[1:]})})),
        ]
    if index.get("initial_datasets"):
        d0 = index["initial_datasets"][0]
        cases += [
            ("initial_hash_mismatch", rezip(data, {"lineage/index.json": dumps(
                {**index, "initial_datasets": [{**d0, "initial_hash": "0" * 64}] + index["initial_datasets"][1:]})})),
            ("initial_meta_missing", rezip(data, {"lineage/index.json": dumps(
                {**index, "initial_datasets": index["initial_datasets"][1:]})})),
        ]
    return cases


def outcome(load, data):
    try:
        load(data)
        return {"raised": None}
    except Exception as exc:  # recording the exact failure is the point of this helper
        cause = exc.__cause__
        return {"raised": type(exc).__name__, "message": str(exc),
                "cause": type(cause).__name__ if cause is not None else None}


def v2_container(data):
    env = _json_entry(data, "state.json")
    env["save_format_version"] = 2
    return rezip(data, {"state.json": json.dumps(env, ensure_ascii=False).encode("utf-8")},
                 drop=("lineage/index.json",))


def test_container_layout_matches_golden():
    from dataio.state_persistence import save_state_bytes
    data = save_state_bytes(S.golden_state())
    z = zipfile.ZipFile(io.BytesIO(data))
    layout = {"entries": [[i.filename, i.compress_type] for i in z.infolist()],
              "lineage_index": normalise(json.loads(z.read("lineage/index.json").decode("utf-8"))),
              "members_index": json.loads(z.read("state.json").decode("utf-8"))["members"]}
    S.check_golden("container_layout", layout)


def test_damaged_container_errors_match_golden():
    from dataio.state_persistence import load_state_bytes
    data = S.golden_state_bytes()
    snapshot = {label: outcome(load_state_bytes, bad) for label, bad in corruption_cases(data)}
    assert all(v["raised"] for v in snapshot.values()), {k: v for k, v in snapshot.items() if not v["raised"]}
    expected = S.read_golden("container_errors")
    # The historical golden records unsafe member diagnostics; retain all other expectations.
    expected.update({
        "member_file_missing": {"raised": "ValueError", "cause": None,
                                "message": "state_persistence: missing or unreadable member data"},
        "member_quote_out_of_range": {"raised": "ValueError", "cause": None,
                                      "message": "state_persistence: invalid member entry"},
        "member_row_count": {"raised": "ValueError", "cause": None,
                             "message": "state_persistence: member row-count mismatch"},
    })
    assert snapshot == expected, {key: snapshot[key] for key in snapshot if snapshot[key] != expected.get(key)}


def _payload_diagnostic_cases():
    scheme = "VERY_SENSITIVE_SCHEME_VALUE"
    member = "VERY_SENSITIVE_MEMBER_VALUE"
    path = r"C:\synthetic-private-path\member-save.ttsave"
    return [
        ("plain_dict", {"secret": scheme, "path": path}, "dict"),
        ("missing_fields", {"__dataclass__": "SchemeState", "extra": scheme}, "fields"),
        ("wrong_fields", {"__dataclass__": "SchemeState", "fields": 42, "extra": member}, "fields"),
        ("unknown_type", {"__dataclass__": scheme, "fields": {"secret": member}}, "class"),
        ("bad_dict", {"__dict__": [[member]]}, "dict"),
        ("nested_dict", {"__dict__": [[{"secret": scheme, "path": path}, member]]}, "dict"),
        ("unsupported_tuple", {"__tuple__": [member, path]}, "dict"),
        ("invalid_date", {"__date__": scheme}, "date"),
    ]


def _diagnostic_problem(error, category):
    path = r"C:\synthetic-private-path\member-save.ttsave"
    markers = ("VERY_SENSITIVE_SCHEME_VALUE", "VERY_SENSITIVE_MEMBER_VALUE",
               path, path.replace("\\", "\\\\"))
    pending = [error]
    seen = set()
    total_length = 0
    while pending:
        current = pending.pop()
        if id(current) in seen:
            continue
        seen.add(id(current))
        message = str(current)
        total_length += len(message)
        document = getattr(current, "doc", "")
        if total_length > 512 or any(marker in message or marker in document for marker in markers):
            return "sensitive or unbounded exception"
        if current.__cause__ is not None:
            pending.append(current.__cause__)
        if current.__context__ is not None:
            pending.append(current.__context__)
    if category not in str(error).lower():
        return "missing structural category"
    return None


def _assert_rejected_safely(cases):
    from dataio.state_persistence import load_state_any
    failures = []
    for label, data, category in cases:
        existing = object()
        current = existing
        try:
            current = load_state_any(data)
        except Exception as error:
            problem = _diagnostic_problem(error, category)
            if problem:
                failures.append((label, problem))
        else:
            failures.append((label, "unexpectedly accepted"))
        if current is not existing:
            failures.append((label, "existing state replaced"))
    assert not failures, failures


def test_malformed_payload_diagnostics_are_safe():
    original = S.golden_state_bytes()
    envelope = _json_entry(original, "state.json")
    cases = []
    for label, payload, category in _payload_diagnostic_cases():
        for version in (1, 2, 3):
            env = ({"save_format_version": 1, "payload": payload} if version == 1
                   else {**envelope, "save_format_version": version, "payload": payload})
            data = json.dumps(env).encode()
            if version != 1:
                data = rezip(original, {"state.json": data})
            cases.append((f"v{version}_{label}", data, category))
    _assert_rejected_safely(cases)


def test_malformed_version_and_json_diagnostics_are_safe():
    original = S.golden_state_bytes()
    envelope = _json_entry(original, "state.json")
    scheme = "VERY_SENSITIVE_SCHEME_VALUE"
    member = "VERY_SENSITIVE_MEMBER_VALUE"
    path = r"C:\synthetic-private-path\member-save.ttsave"
    versions = [
        ("future", 99), ("dictionary", {"secret": scheme, "path": path}),
        ("list", [member, path]), ("long_string", scheme * 1000), ("missing", None),
    ]
    cases = []
    for version in (1, 2, 3):
        for label, value in versions:
            env = ({"save_format_version": 1, "payload": {}} if version == 1
                   else {**envelope, "save_format_version": version})
            if label == "missing":
                del env["save_format_version"]
            else:
                env["save_format_version"] = value
            data = json.dumps(env).encode()
            if version != 1:
                data = rezip(original, {"state.json": data})
            cases.append((f"v{version}_{label}", data, "version"))
        malformed = json.dumps({"secret": scheme, "path": path})[:-1].encode()
        if version != 1:
            malformed = rezip(original, {"state.json": malformed})
        cases.append((f"v{version}_json", malformed, "expect"))
    _assert_rejected_safely(cases)


def test_valid_save_formats_and_previously_accepted_fields_remain_supported():
    from dataio.state_persistence import load_state_any, save_state_json, save_state_to_dict, load_state_from_dict
    state = S.golden_state()
    saved = save_state_json(state)
    assert save_state_to_dict(load_state_any(saved.encode())) == json.loads(saved)
    original = S.golden_state_bytes()
    assert load_state_any(v2_container(original))
    assert load_state_any(original)
    accepted = {"save_format_version": 1, "payload": {"__dataclass__": "SchemeState", "fields": []}}
    assert load_state_from_dict(accepted) is not None
    for version in (True, 1.0):
        assert load_state_from_dict({**accepted, "save_format_version": version}) is not None


def test_json_diagnostic_preserves_safe_position_without_retaining_document():
    from dataio.state_persistence import load_state_any
    text = '{\n  "secret": "VERY_SENSITIVE_SCHEME_VALUE",\n  "value": }'
    try:
        json.loads(text)
    except json.JSONDecodeError as original:
        expected = (str(original), original.pos, original.lineno, original.colno)
    try:
        load_state_any(text.encode())
        raise AssertionError("malformed JSON was accepted")
    except json.JSONDecodeError as error:
        assert (str(error), error.pos, error.lineno, error.colno) == expected
        assert not error.doc
        assert error.__cause__ is None and error.__context__ is None


_MEMBER_MARKERS = ("VERY_SENSITIVE_MEMBER_VALUE", "VERY_SENSITIVE_MEMBER_ID",
                   "VERY_SENSITIVE_SHEET_NAME", r"C:\synthetic-private-path\members.parquet",
                   "members/q0_s0.parquet")


def _member_error_problem(error):
    seen = set()
    pending = [error]
    total = 0
    while pending:
        current = pending.pop()
        if id(current) in seen:
            continue
        seen.add(id(current))
        message = str(current)
        total += len(message)
        if any(value in message or value.replace("\\", "\\\\") in message for value in _MEMBER_MARKERS):
            return "sensitive content"
        pending.extend(e for e in (current.__cause__, current.__context__) if e is not None)
    if total > 512:
        return "unbounded exception chain"
    if "member" not in str(error).lower():
        return "missing member scope"
    return None


def _parquet_bytes(frame):
    output = io.BytesIO()
    frame.write_parquet(output)
    return output.getvalue()


def _member_parquet_cases():
    import polars as pl
    marker = _MEMBER_MARKERS[0]
    return [
        ("corrupt", b"not parquet " + marker.encode()),
        ("text_list", _parquet_bytes(pl.DataFrame({"name": [[marker]]}))),
        ("integer", _parquet_bytes(pl.DataFrame({"gla_cat": [marker]}))),
        ("float", _parquet_bytes(pl.DataFrame({"waiver_pct": [marker]}))),
        ("salary", _parquet_bytes(pl.DataFrame({"salary": [marker, _MEMBER_MARKERS[1], marker]}))),
        ("long_salary", _parquet_bytes(pl.DataFrame({"salary": [marker * 1000]}))),
        ("binary", _parquet_bytes(pl.DataFrame({"salary": [marker.encode()]}))),
        ("unknown_only", _parquet_bytes(pl.DataFrame({_MEMBER_MARKERS[1]: [marker]}))),
        ("empty_bytes", b""),
    ]


def _member_entry_cases(entry):
    marker, member_id, sheet, path = _MEMBER_MARKERS[:4]
    extra = {"secret": member_id, "extra_sheet": sheet}
    def omit(key):
        return {k: v for k, v in entry.items() if k != key} | extra
    return [
        ("missing_file", omit("file")),
        ("null_file", {**entry, **extra, "file": None}),
        ("wrong_file", {**entry, **extra, "file": []}),
        ("missing_sheet", omit("sheet")),
        ("wrong_sheet", {**entry, **extra, "sheet": []}),
        ("missing_rows", omit("rows")),
        ("wrong_rows", {**entry, **extra, "rows": marker}),
        ("missing_archive", {**entry, **extra, "file": "members/" + marker + ".parquet"}),
        ("path", {**entry, **extra, "file": path}),
        ("long_path", {**entry, **extra, "file": "members/" + marker * 1000}),
        ("row_count", {**entry, **extra, "rows": entry["rows"] + 1}),
    ]


def _check_member_failure(label, action, failures, expected=None):
    existing = object()
    current = existing
    try:
        current = action()
    except Exception as error:
        problem = _member_error_problem(error)
        if problem:
            failures.append((label, problem))
        elif expected and expected not in str(error):
            failures.append((label, "missing expected structural field"))
    else:
        failures.append((label, "unexpectedly accepted"))
    if current is not existing:
        failures.append((label, "existing state replaced"))


def test_member_entry_read_diagnostics_are_safe():
    from dataio.state_persistence import load_state_any
    original = S.golden_state_bytes()
    failures = []
    for version in (2, 3):
        data = v2_container(original) if version == 2 else original
        env = _json_entry(data, "state.json")
        for label, entry in _member_entry_cases(env["members"][0]):
            candidate = {**env, "members": [entry, *env["members"][1:]]}
            broken = rezip(data, {"state.json": json.dumps(candidate).encode()})
            field = {"missing_file": "file", "missing_sheet": "sheet", "missing_rows": "rows"}.get(label)
            _check_member_failure(f"v{version}_{label}", lambda: load_state_any(broken), failures, field)
        later = {k: v for k, v in env["members"][1].items() if k != "file"}
        candidate = {**env, "members": [env["members"][0], later, *env["members"][2:]]}
        broken = rezip(data, {"state.json": json.dumps(candidate).encode()})
        _check_member_failure(f"v{version}_later_entry", lambda: load_state_any(broken), failures)
    assert not failures, failures


def test_member_parquet_read_diagnostics_are_safe():
    from dataio.member_store import rows_from_parquet_bytes
    from dataio.state_persistence import load_state_any
    import polars as pl
    from unittest.mock import patch

    original = S.golden_state_bytes()
    failures = []
    for label, body in _member_parquet_cases():
        column = {"text_list": "name", "integer": "gla_cat", "float": "waiver_pct",
                  "salary": "salary", "long_salary": "salary", "binary": "salary"}.get(label)
        _check_member_failure(f"direct_{label}", lambda: rows_from_parquet_bytes(body), failures, column)
        for version in (2, 3):
            data = v2_container(original) if version == 2 else original
            name = _json_entry(data, "state.json")["members"][0]["file"]
            broken = rezip(data, {name: body})
            _check_member_failure(f"v{version}_{label}", lambda: load_state_any(broken), failures, column)
    def failing_rows(frame, **kwargs):
        yield {"name": "first"}
        raise pl.exceptions.ComputeError(_MEMBER_MARKERS[0])

    body = _parquet_bytes(pl.DataFrame({"name": ["first"]}))
    with patch.object(pl.DataFrame, "iter_rows", failing_rows):
        _check_member_failure("row_iteration", lambda: rows_from_parquet_bytes(body), failures)
        for version in (2, 3):
            data = v2_container(original) if version == 2 else original
            name = _json_entry(data, "state.json")["members"][0]["file"]
            broken = rezip(data, {name: body})
            _check_member_failure(f"v{version}_row_iteration", lambda: load_state_any(broken), failures)
    assert not failures, failures


def test_member_read_compatibility_and_defaults():
    import polars as pl
    from dataio.member_store import rows_from_parquet_bytes, rows_to_parquet_bytes
    from dataio.state_persistence import load_state_any
    from rules.member_data import MemberRow

    original = [MemberRow(name="first", member_id="", salary=1200.5, gla_cat=1001),
                MemberRow(name="second", member_id="", salary=None, gla_cat=None),
                MemberRow(name="first", member_id="", salary=1200.5, gla_cat=1001)]
    assert rows_from_parquet_bytes(rows_to_parquet_bytes(original)) == original
    partial = pl.DataFrame({_MEMBER_MARKERS[1]: ["ignored", "ignored"], "salary": [1, None],
                           "member_id": ["001", None], "name": ["first", "second"]})
    rows = rows_from_parquet_bytes(_parquet_bytes(partial))
    assert [(r.name, r.member_id, r.salary, r.gla_cat) for r in rows] == [
        ("first", "001", 1.0, None), ("second", "", None, None)]
    numeric = rows_from_parquet_bytes(_parquet_bytes(pl.DataFrame({"salary": ["1200.5"], "gla_cat": ["1001"]})))
    assert (numeric[0].salary, numeric[0].gla_cat) == (1200.5, 1001)
    assert rows_from_parquet_bytes(_parquet_bytes(pl.DataFrame(schema={"name": pl.String}))) == []
    data = v2_container(S.golden_state_bytes())
    env = _json_entry(data, "state.json")
    for sheet in (None, 42):
        entry = {**env["members"][0], "sheet": sheet}
        candidate = {**env, "members": [entry, *env["members"][1:]]}
        assert load_state_any(rezip(data, {"state.json": json.dumps(candidate).encode()}))


def lineage_index_cases(index):
    def edit(label, update):
        candidate = copy.deepcopy(index)
        candidate["future_index_metadata"] = "VERY_SENSITIVE_LINEAGE_VALUE"
        candidate["quote_lineage"][0]["future_entry_metadata"] = "VERY_SENSITIVE_LINEAGE_VALUE"
        update(candidate)
        return label, candidate

    return [
        edit("missing_quote_lineage", lambda i: i.pop("quote_lineage")),
        edit("null_quote_lineage", lambda i: i.update(quote_lineage=None)),
        edit("wrong_quote_lineage", lambda i: i.update(quote_lineage={})),
        edit("missing_initial_datasets", lambda i: i.pop("initial_datasets")),
        edit("null_initial_datasets", lambda i: i.update(initial_datasets=None)),
        edit("wrong_initial_datasets", lambda i: i.update(initial_datasets={})),
        edit("missing_schema_version", lambda i: i.pop("schema_version")),
        edit("null_schema_version", lambda i: i.update(schema_version=None)),
        edit("future_schema_version", lambda i: i.update(schema_version=99)),
        edit("wrong_schema_version", lambda i: i.update(schema_version={"value": "VERY_SENSITIVE_LINEAGE_VALUE"})),
        edit("empty_quote_lineage", lambda i: i.update(quote_lineage=[])),
        edit("empty_initial_datasets", lambda i: (i.update(initial_datasets=[]),
             [e.update(initial_file=None) for e in i["quote_lineage"]])),
        edit("initial_missing_file", lambda i: i["initial_datasets"][0].pop("file")),
        edit("initial_null_file", lambda i: i["initial_datasets"][0].update(file=None)),
        edit("initial_wrong_file", lambda i: i["initial_datasets"][0].update(file={})),
        edit("initial_missing_hash", lambda i: i["initial_datasets"][0].pop("initial_hash")),
        edit("initial_null_hash", lambda i: i["initial_datasets"][0].update(initial_hash=None)),
        edit("initial_wrong_hash", lambda i: i["initial_datasets"][0].update(initial_hash={})),
        edit("unreferenced_initial_missing_hash", lambda i: (
            i["quote_lineage"][0].update(initial_file=None), i["initial_datasets"][0].pop("initial_hash"))),
        edit("quote_missing_changes_file", lambda i: i["quote_lineage"][0].pop("changes_file")),
        edit("quote_null_changes_file", lambda i: i["quote_lineage"][0].update(changes_file=None)),
        edit("quote_missing_index", lambda i: i["quote_lineage"][0].pop("quote")),
        edit("quote_null_index", lambda i: i["quote_lineage"][0].update(quote=None)),
        edit("quote_wrong_index_type", lambda i: i["quote_lineage"][0].update(quote={})),
        edit("missing_change_count", lambda i: i["quote_lineage"][0].pop("change_count")),
        edit("duplicate_initial_file", lambda i: i["initial_datasets"].append(
            copy.deepcopy(i["initial_datasets"][0]))),
        edit("duplicate_initial_file_shadowed_missing_hash", lambda i: (
            i["initial_datasets"].insert(0, copy.deepcopy(i["initial_datasets"][0])),
            i["initial_datasets"][0].pop("initial_hash"))),
        edit("duplicate_initial_file_final_missing_hash", lambda i: (
            i["initial_datasets"].append(copy.deepcopy(i["initial_datasets"][0])),
            i["initial_datasets"][-1].pop("initial_hash"))),
        edit("unknown_metadata", lambda i: None),
    ]


def test_lineage_index_required_structure_and_unknown_metadata():
    from dataio.state_persistence import load_state_bytes
    data = S.golden_state_bytes()
    index = _json_entry(data, "lineage/index.json")
    failures = []
    for label, candidate in lineage_index_cases(index):
        body = json.dumps(candidate).encode("utf-8")
        result = outcome(load_state_bytes, rezip(data, {"lineage/index.json": body}))
        message = result.get("message", "")
        if label in ("empty_quote_lineage", "empty_initial_datasets", "unknown_metadata",
                     "missing_change_count", "duplicate_initial_file", "unreferenced_initial_missing_hash",
                     "duplicate_initial_file_shadowed_missing_hash"):
            if result["raised"] is not None:
                failures.append((label, result["raised"]))
            continue
        field = ("schema_version" if "schema_version" in label else
                 "quote_lineage" if "quote_lineage" in label else
                 "initial_datasets" if "initial_datasets" in label else
                 "initial_hash" if "hash" in label else
                 "changes_file" if "changes_file" in label else
                 "file" if "initial_" in label else "quote")
        if (result["raised"] != "ValueError" or field not in message
                or "VERY_SENSITIVE_LINEAGE_VALUE" in message
                or "lineage/changes/" in message):
            failures.append((label, result["raised"], field))
    assert not failures, failures


def test_invalid_lineage_index_precedes_lineage_reads_and_preserves_open_state():
    from tests import test_ui_flows as ui
    data = S.golden_state_bytes()
    env = ui._env()
    state = ui._state()
    original_lineage = state.active_quote().member_lineage
    stub = ui._main_window_stub(env, state)
    target = S.user_dir() / "invalid-lineage.ttsave"
    for later in (False, True):
        index = _json_entry(data, "lineage/index.json")
        initial_file = index["initial_datasets"][0]["file"]
        if later:
            entry = copy.deepcopy(index["quote_lineage"][0])
            entry.pop("changes_file")
            index["quote_lineage"].append(entry)
        else:
            index.pop("quote_lineage")
        index["future_index_metadata"] = "VERY_SENSITIVE_LINEAGE_VALUE"
        broken = rezip(data, {"lineage/index.json": json.dumps(index).encode()},
                       drop=() if later else (initial_file,))
        target.write_bytes(broken)
        ui.FakeFD.open_path = str(target)
        ui.FakeMB.reset()
        stub._open_progress()
        assert stub.state is state and not stub.adopted
        assert state.active_quote().member_lineage is original_lineage
        assert ui.FakeMB.kinds() == ["critical"]
        message = ui.FakeMB.calls[-1][1]
        assert ("changes_file" if later else "quote_lineage") in message
        assert "VERY_SENSITIVE_LINEAGE_VALUE" not in message and initial_file not in message


def test_lineage_entry_failures_do_not_expose_data_or_paths():
    from dataio.state_persistence import load_state_bytes
    data = S.golden_state_bytes()
    index = _json_entry(data, "lineage/index.json")
    initial_hash = index["initial_datasets"][0]["initial_hash"]
    final_hash = index["quote_lineage"][0]["final_snapshot"]["member_book_hash"]
    path = r"C:\private\VERY_SENSITIVE_LINEAGE_VALUE"
    for mode in ("missing_file", "bad_count"):
        candidate = copy.deepcopy(index)
        entry = candidate["quote_lineage"][0]
        entry["future_entry_metadata"] = "VERY_SENSITIVE_LINEAGE_VALUE"
        entry["path_marker"] = path
        if mode == "missing_file":
            entry["changes_file"] = path
        else:
            entry["change_count"] += 1
        broken = rezip(data, {"lineage/index.json": json.dumps(candidate).encode()})
        try:
            load_state_bytes(broken)
            raise AssertionError("malformed lineage was accepted")
        except ValueError as error:
            assert "lineage entry" in str(error)
            assert "VERY_SENSITIVE_LINEAGE_VALUE" not in str(error)
            assert path not in str(error)
            assert initial_hash not in str(error) and final_hash not in str(error)
            assert "lineage/initial/" not in str(error) and "lineage/changes/" not in str(error)
            assert error.__cause__ is None


def test_all_lineage_entries_are_validated_before_any_change_file_is_read():
    from dataio.state_persistence import load_state_bytes
    data = S.golden_state_bytes()
    index = _json_entry(data, "lineage/index.json")
    entry = copy.deepcopy(index["quote_lineage"][0])
    entry.pop("changes_file")
    entry["future_entry_metadata"] = "VERY_SENSITIVE_LINEAGE_VALUE"
    index["quote_lineage"].append(entry)
    broken = rezip(data, {"lineage/index.json": json.dumps(index).encode()},
                   drop=("lineage/changes/q0.parquet",))
    try:
        load_state_bytes(broken)
        raise AssertionError("malformed lineage was accepted")
    except ValueError as error:
        assert "changes_file" in str(error)
        assert "VERY_SENSITIVE_LINEAGE_VALUE" not in str(error)
        assert "lineage/changes/" not in str(error)


def test_lineage_unknown_metadata_preserves_existing_roundtrip_policy():
    from dataio.state_persistence import load_state_bytes, save_state_bytes
    data = S.golden_state_bytes()
    index = _json_entry(data, "lineage/index.json")
    index["future_index_metadata"] = "root"
    index["quote_lineage"][0]["future_entry_metadata"] = "quote"
    index["initial_datasets"][0]["future_initial_metadata"] = {"key": "initial"}
    restored = load_state_bytes(rezip(data, {"lineage/index.json": json.dumps(index).encode()}))
    reloaded = _json_entry(save_state_bytes(restored), "lineage/index.json")
    assert "future_index_metadata" not in reloaded
    assert "future_entry_metadata" not in reloaded["quote_lineage"][0]
    assert reloaded["initial_datasets"][0]["future_initial_metadata"] == {"key": "initial"}


def test_v2_container_upgrades_to_legacy_baseline():
    from dataio.state_persistence import load_state_any
    state = load_state_any(v2_container(S.golden_state_bytes()))
    for quote in state.quotes:
        assert quote.member_lineage.get("lineage_status") == "legacy_baseline", quote.member_lineage
    S.check_golden("v2_upgrade", normalise(json.loads(S.canonical(state))))


def _with_extra_entries(data, entries):
    source = zipfile.ZipFile(io.BytesIO(data))
    output = io.BytesIO()
    with warnings.catch_warnings():
        warnings.simplefilter("ignore", UserWarning)
        with zipfile.ZipFile(output, "w") as target:
            for info in source.infolist():
                target.writestr(info, source.read(info))
            for info, content in entries:
                target.writestr(info, content, compress_type=zipfile.ZIP_DEFLATED)
    return output.getvalue()


def _assert_invalid(data, message):
    from dataio.state_persistence import load_state_bytes
    try:
        load_state_bytes(data)
    except ValueError as exc:
        assert message in str(exc).lower(), str(exc)
    else:
        raise AssertionError(f"accepted invalid container: {message}")


def test_archive_entry_count_and_member_size_boundaries():
    from dataio.state_persistence import load_state_bytes
    data = S.golden_state_bytes()
    count = len(zipfile.ZipFile(io.BytesIO(data)).infolist())
    entries = [(f"extra/{i}", b"") for i in range(256 - count)]
    assert load_state_bytes(_with_extra_entries(data, entries))
    _assert_invalid(_with_extra_entries(data, entries + [("extra/overflow", b"")]), "too many")

    block = random.Random(42).randbytes(16384)
    payload = block * 320
    assert len(payload) == 5 * 1024 * 1024
    assert load_state_bytes(_with_extra_entries(data, [("extra/member", payload)]))
    _assert_invalid(_with_extra_entries(data, [("extra/member", payload + b"x")]), "member too large")


def test_archive_total_uncompressed_boundary():
    from dataio.state_persistence import load_state_bytes
    data = S.golden_state_bytes()
    original_size = sum(i.file_size for i in zipfile.ZipFile(io.BytesIO(data)).infolist())
    block = random.Random(42).randbytes(16384)
    payload = block * 320
    limit = 25 * 1024 * 1024
    remaining = limit - original_size
    entries = []
    while remaining:
        size = min(len(payload), remaining)
        entries.append((f"extra/{len(entries)}", payload[:size]))
        remaining -= size
    assert load_state_bytes(_with_extra_entries(data, entries))
    entries[-1] = (entries[-1][0], entries[-1][1] + b"x")
    _assert_invalid(_with_extra_entries(data, entries), "expands beyond")


def test_archive_rejects_high_ratio_duplicate_and_ambiguous_names():
    data = S.golden_state_bytes()
    _assert_invalid(_with_extra_entries(data, [("extra/compressed", b"x" * 100000)]), "compression ratio")
    _assert_invalid(_with_extra_entries(data, [("state.json", b"duplicate")]), "duplicate")
    mixed = _with_extra_entries(data, [("extra/item", b"a"), ("extra@item", b"b")])
    _assert_invalid(mixed.replace(b"extra@item", b"extra\\item"), "unsafe")
    _assert_invalid(_with_extra_entries(data, [("extra/../item", b"a")]), "unsafe")
    _assert_invalid(_with_extra_entries(data, [("extra/item", b"a"), ("extra/item/child", b"b")]),
                    "conflicting")


def test_archive_byte_limit_is_enforced_for_direct_bytes():
    data = b"PK\x03\x04" + b"\0" * (10 * 1024 * 1024 - 3)
    _assert_invalid(data, "too large")


def test_archive_rejects_encrypted_and_special_members():
    import stat
    import struct

    data = _with_extra_entries(S.golden_state_bytes(), [("encrypted", b"payload")])
    marker = b"PK\x01\x02"
    offset = data.find(marker)
    changed = bytearray(data)
    struct.pack_into("<H", changed, offset + 8, struct.unpack_from("<H", data, offset + 8)[0] | 1)
    _assert_invalid(bytes(changed), "encrypted")

    special = zipfile.ZipInfo("extra/link")
    special.create_system = 3
    special.external_attr = (stat.S_IFLNK | 0o777) << 16
    _assert_invalid(_with_extra_entries(S.golden_state_bytes(), [(special, b"target")]), "unsupported")


def test_archive_rejects_malformed_and_empty_zip():
    _assert_invalid(b"PK\x03\x04invalid", "not a readable save container")
    output = io.BytesIO()
    with zipfile.ZipFile(output, "w"):
        pass
    _assert_invalid(output.getvalue(), "not a readable save container")


def test_archive_rejects_corruption_in_an_unreferenced_member():
    import struct

    data = _with_extra_entries(S.golden_state_bytes(), [("extra/damaged", b"unreferenced data")])
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        info = archive.getinfo("extra/damaged")
    name_size, extra_size = struct.unpack_from("<HH", data, info.header_offset + 26)
    start = info.header_offset + 30 + name_size + extra_size
    damaged = bytearray(data)
    damaged[start] ^= 0xFF
    _assert_invalid(bytes(damaged), "not a readable save container")


def test_archive_rejects_corrupt_supported_compression_methods():
    import struct

    original = S.golden_state_bytes()
    for method in (zipfile.ZIP_BZIP2, zipfile.ZIP_LZMA):
        source = zipfile.ZipFile(io.BytesIO(original))
        output = io.BytesIO()
        with zipfile.ZipFile(output, "w") as archive:
            for info in source.infolist():
                archive.writestr(info, source.read(info))
            archive.writestr("extra/corrupt", b"non-sensitive test data", compress_type=method)
        data = output.getvalue()
        with zipfile.ZipFile(io.BytesIO(data)) as archive:
            info = archive.getinfo("extra/corrupt")
        name_size, extra_size = struct.unpack_from("<HH", data, info.header_offset + 26)
        start = info.header_offset + 30 + name_size + extra_size
        damaged = bytearray(data)
        damaged[start:start + info.compress_size] = b"\xff" * info.compress_size
        _assert_invalid(bytes(damaged), "not a readable save container")


def test_archive_actual_read_size_is_bounded():
    from unittest.mock import patch
    from dataio import state_persistence as P
    data = S.golden_state_bytes()
    real_open = zipfile.ZipFile.open

    def oversized_open(archive, name, *args, **kwargs):
        if getattr(name, "filename", name) == "state.json":
            return io.BytesIO(b"x" * (P.MAX_SAVE_MEMBER_BYTES + 1))
        return real_open(archive, name, *args, **kwargs)

    with patch.object(zipfile.ZipFile, "open", oversized_open):
        _assert_invalid(data, "member too large")


def test_launcher_modules_are_stdlib_only_under_isolated_mode():
    """run.bat starts sync_and_run.py with `python -I`: no user site-packages, no script dir."""
    probe = ("import sys, importlib; sys.path.insert(0, sys.argv[1]); sys.dont_write_bytecode = True\n"
             "for m in ('ship_rules', 'sync_and_run', 'tools.build_manifest'): importlib.import_module(m)\n"
             "bad = {'pandas', 'polars', 'PySide6', 'openpyxl', 'pyarrow', 'numpy'} & "
             "{k.split('.')[0] for k in sys.modules}\n"
             "print('THIRD_PARTY=' + ','.join(sorted(bad)))\n")
    r = subprocess.run([sys.executable, "-I", "-B", "-c", probe, str(S.PYTHON_APP_ROOT)], cwd=tempfile.gettempdir(),
                       capture_output=True, text=True, timeout=120)
    assert r.returncode == 0, r.stderr[-2000:]
    assert "THIRD_PARTY=\n" in r.stdout or r.stdout.strip() == "THIRD_PARTY=", r.stdout


def test_product_registry_is_complete_whatever_is_imported_first():
    import importlib
    import products
    for p in products.PRODUCTS:
        importlib.import_module(type(p).__module__)
    assert len(products.PRODUCTS) == len({p.code for p in products.PRODUCTS}) == 15
    assert all(products.get(p.code) is p for p in products.PRODUCTS)
    assert products.resolve("education guardian")[1] == "guardian"


if __name__ == "__main__":
    from tests.run_tests import main
    sys.exit(main(["--file", __file__]))
