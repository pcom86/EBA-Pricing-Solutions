"""Scheme reference-data export: determinism, checksum, and legacy parity.

Collected by tests/run_tests.py. Every export writes into a temp folder, never into artifacts/.
"""
import hashlib
import json
import tempfile
from pathlib import Path

import _support as S

from tools import export_scheme_reference_data as exp
from rules import scheme_master_data as smd


def test_exporter_is_under_the_python_tools_root():
    assert Path(exp.__file__).resolve().parent == S.PYTHON_APP_ROOT / "tools"


def _export(folder: Path) -> Path:
    exp.main(["--output-dir", str(folder)])
    return folder


def _snapshot(folder: Path) -> dict:
    return json.loads((folder / exp.SNAPSHOT_FILE).read_bytes().decode("utf-8"))


def test_repeated_exports_are_byte_identical():
    with tempfile.TemporaryDirectory() as a, tempfile.TemporaryDirectory() as b:
        first, second = _export(Path(a)), _export(Path(b))
        first_snapshot = (first / exp.SNAPSHOT_FILE).read_bytes()
        second_snapshot = (second / exp.SNAPSHOT_FILE).read_bytes()
        assert first_snapshot == second_snapshot

        first_checksum = (first / exp.CHECKSUM_FILE).read_text(encoding="ascii").split()[0]
        second_checksum = (second / exp.CHECKSUM_FILE).read_text(encoding="ascii").split()[0]
        assert first_checksum == second_checksum
        assert first_checksum == hashlib.sha256(first_snapshot).hexdigest()
        assert second_checksum == hashlib.sha256(second_snapshot).hexdigest()

        assert (first / exp.LEGACY_FILE).read_bytes() == (second / exp.LEGACY_FILE).read_bytes()


def test_checksum_sidecar_matches_snapshot_bytes():
    with tempfile.TemporaryDirectory() as tmp:
        folder = _export(Path(tmp))
        data = (folder / exp.SNAPSHOT_FILE).read_bytes()
        sidecar = (folder / exp.CHECKSUM_FILE).read_bytes().decode("ascii")
        assert sidecar == f"{hashlib.sha256(data).hexdigest()}  {exp.SNAPSHOT_FILE}\n", sidecar
        assert not data.startswith(b"\xef\xbb\xbf"), "snapshot must not have a BOM"
        assert b"\r" not in data and b"\n" not in data.rstrip(b"\n"), "compact single-line JSON"


def test_snapshot_keys_are_sorted_and_arrays_keep_source_order():
    with tempfile.TemporaryDirectory() as tmp:
        folder = _export(Path(tmp))
        text = (folder / exp.SNAPSHOT_FILE).read_text(encoding="utf-8")
        snap = json.loads(text)
        assert list(snap.keys()) == sorted(snap.keys())
        assert snap["schemaVersion"] == exp.SCHEMA_VERSION
        assert snap["options"]["quoteType"] == list(smd.options("Quote Type"))
        assert snap["options"]["intermediary"] == list(smd.options("Intermediary"))


def test_rates_and_thresholds_are_raw_json_numbers_not_strings_or_exponents():
    with tempfile.TemporaryDirectory() as tmp:
        folder = _export(Path(tmp))
        text = (folder / exp.SNAPSHOT_FILE).read_text(encoding="utf-8")
        assert '"rate":0.075' in text
        assert '"threshold":null' in text
        snap = json.loads(text)
        for band in snap["commissionBands"]:
            assert isinstance(band["rate"], (int, float)) and not isinstance(band["rate"], bool)
            assert "e" not in json.dumps(band["rate"]).lower()


def test_number_token_rejects_exponent_and_non_finite_values():
    for bad in (1e-05, 1e16, float("nan"), float("inf"), True):
        try:
            exp.number_token(bad)
        except (ValueError, TypeError):
            continue
        raise AssertionError(f"number_token accepted {bad!r}")
    assert exp.number_token(0.075) == "0.075"
    assert exp.number_token(200000) == "200000"


def test_options_match_scheme_master_data_exactly():
    with tempfile.TemporaryDirectory() as tmp:
        snap = _snapshot(_export(Path(tmp)))
    for key, label in exp.OPTION_LABELS.items():
        expected = [str(v) for v in smd.options(label)]
        assert snap["options"][key] == expected, f"{key} differs from {label!r}"


def test_settings_match_scheme_master_data_dates():
    with tempfile.TemporaryDirectory() as tmp:
        snap = _snapshot(_export(Path(tmp)))
    for key, label in exp.SETTING_LABELS.items():
        assert snap["settings"][key] == smd.field_min_date(label).isoformat(), key


def test_doer_checker_and_secondary_industries_match_legacy_order():
    with tempfile.TemporaryDirectory() as tmp:
        snap = _snapshot(_export(Path(tmp)))
    for role in exp.ROLES:
        for quote_type in smd.options("Quote Type"):
            names = [r["name"] for r in snap["doerCheckerAssignments"]
                     if r["role"] == role and r["quoteType"] == quote_type]
            assert names == smd.doer_checker_options(role, quote_type), (role, quote_type)
    primaries = {i["primaryIndustry"] for i in snap["secondaryIndustries"]}
    for primary in primaries:
        values = [i["value"] for i in snap["secondaryIndustries"] if i["primaryIndustry"] == primary]
        assert values == smd.secondary_industry_options(primary), primary


def test_commission_bands_match_legacy_lookup_for_every_group():
    with tempfile.TemporaryDirectory() as tmp:
        snap = _snapshot(_export(Path(tmp)))
    groups = {(b["commissionScale"], b["intermediary"]) for b in snap["commissionBands"]}
    assert groups, "no commission bands exported"
    for scale, intermediary in groups:
        exported = sorted(
            ((b["bandNumber"], b["rate"], b["threshold"]) for b in snap["commissionBands"]
             if (b["commissionScale"], b["intermediary"]) == (scale, intermediary)),
        )
        legacy = [(b["band"], b["rate"], b["threshold"]) for b in smd.commission_band(scale, intermediary)]
        assert [e[0] for e in exported] == [l[0] for l in legacy], (scale, intermediary)
        assert [e[1] for e in exported] == [l[1] for l in legacy], (scale, intermediary)
        assert [e[2] for e in exported] == [l[2] for l in legacy], (scale, intermediary)


def test_no_commission_bands_use_wildcard_intermediary():
    with tempfile.TemporaryDirectory() as tmp:
        snap = _snapshot(_export(Path(tmp)))
    no_commission = [b for b in snap["commissionBands"] if b["commissionScale"] == "No Commission"]
    assert no_commission and all(b["intermediary"] == "*" for b in no_commission)


def test_legacy_oracle_matches_snapshot_bands():
    with tempfile.TemporaryDirectory() as tmp:
        folder = _export(Path(tmp))
        oracle = json.loads((folder / exp.LEGACY_FILE).read_text(encoding="utf-8"))
        snap = _snapshot(folder)
    assert oracle["options"] == snap["options"]
    assert oracle["settings"] == snap["settings"]
    assert oracle["secondaryIndustries"] and oracle["doerCheckerAssignments"]
