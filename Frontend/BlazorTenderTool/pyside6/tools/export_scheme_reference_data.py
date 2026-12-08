"""Export the legacy Scheme reference data as a deterministic, checksummed JSON snapshot for the
C# bootstrap importer (EF ReferenceDataImporter).

Run from pyside6/:  python -m tools.export_scheme_reference_data [--output-dir DIR]

Writes into DIR (default artifacts/scheme-reference-data, which is git-ignored):
  scheme_reference_data.json    the import snapshot (canonical JSON, UTF-8, no BOM)
  scheme_reference_data.sha256  sha256sum-format checksum of the snapshot bytes
  legacy_lookups.json           what rules/scheme_master_data returns for every key (parity oracle)

The raw parquet rows are read directly and cross-checked against the scheme_master_data lookups.
Any disagreement fails the export so a bad snapshot is never written.
"""
import argparse
import hashlib
import json
import math
import sys
from datetime import date
from pathlib import Path

PYTHON_APP_ROOT = Path(__file__).resolve().parents[1]
if str(PYTHON_APP_ROOT) not in sys.path:
    sys.path.insert(0, str(PYTHON_APP_ROOT))

import polars as pl

from rules import scheme_master_data as smd
from rules.shared_data_paths import REPOSITORY_ROOT, SCHEME_MASTER_DATA_DIR

DEFAULT_OUTPUT = REPOSITORY_ROOT / "artifacts" / "scheme-reference-data"
SOURCE_NAME = "tender_tool_master_validations.xlsx"
SNAPSHOT_FILE = "scheme_reference_data.json"
CHECKSUM_FILE = "scheme_reference_data.sha256"
LEGACY_FILE = "legacy_lookups.json"
SCHEMA_VERSION = 1

ROLES = ("Doer", "Checker")
NO_COMMISSION = "No Commission"
WILDCARD = "*"

# Snapshot option key (camelCase, matches the C# wire contract) -> Main Menu label.
OPTION_LABELS = {
    "quoteType": "Quote Type",
    "quoteGroup": "Quote Group",
    "quoteNumber": "Quote Number",
    "intermediary": "Intermediary",
    "branch": "Branch",
    "commissionScale": "Commission Scale",
    "premiumFrequency": "Premium Frequency",
    "feeStructure": "Fee Structure",
    "primaryIndustry": "Industry",
    "region": "Region",
    "salaryDefinition": "Salary Definition",
}

SETTING_LABELS = {
    "effectiveDataMinimumDate": "Effective date of Data",
    "calculationMinimumDate": "Calculation Date",
    "commencementMinimumDate": "Commencement Date",
}


class JsonNumber(str):
    """A pre-formatted JSON number token that is written verbatim."""


def number_token(value):
    if isinstance(value, bool):
        raise ValueError(f"boolean is not a snapshot number: {value!r}")
    if isinstance(value, int):
        return JsonNumber(str(value))
    if isinstance(value, float):
        if not math.isfinite(value):
            raise ValueError(f"non-finite snapshot number: {value!r}")
        text = repr(value)
        if "e" in text or "E" in text:
            raise ValueError(f"exponent notation is not allowed in snapshot numbers: {text}")
        return JsonNumber(text)
    raise TypeError(f"not a number: {value!r}")


def option_text(value):
    if isinstance(value, bool) or not isinstance(value, (str, int)):
        raise TypeError(f"option value must be a string or integer: {value!r}")
    text = str(value)
    if not text or text != text.strip():
        raise ValueError(f"option value is empty or has surrounding whitespace: {value!r}")
    return text


def iso_date(value):
    if not isinstance(value, date):
        raise ValueError(f"settings date is missing or not a date: {value!r}")
    return value.isoformat()


def canonical_json(value) -> bytes:
    """Deterministic JSON: object keys sorted, arrays in source order, no insignificant whitespace."""
    return _dump(value).encode("utf-8")


def _dump(value) -> str:
    if isinstance(value, JsonNumber):
        return str(value)
    if isinstance(value, int) and not isinstance(value, bool):
        return str(value)
    if value is None:
        return "null"
    if value is True:
        return "true"
    if value is False:
        return "false"
    if isinstance(value, str):
        return json.dumps(value, ensure_ascii=False)
    if isinstance(value, list):
        return "[" + ",".join(_dump(item) for item in value) + "]"
    if isinstance(value, dict):
        members = (json.dumps(key, ensure_ascii=False) + ":" + _dump(value[key])
                   for key in sorted(value))
        return "{" + ",".join(members) + "}"
    raise TypeError(f"unsupported snapshot value: {value!r}")


def read_raw_rows():
    """Raw legacy rows, read directly from the parquet files, in source order."""
    fields = pl.read_parquet(SCHEME_MASTER_DATA_DIR / "master_validation_list.parquet").iter_rows(named=True)
    keyed = [row for row in fields if row["field_type"] == "keyed_table"]
    if len(keyed) != 1 or not keyed[0]["resolved_options"]:
        raise ValueError("expected exactly one populated keyed_table row (commission bands)")
    bands = json.loads(keyed[0]["resolved_options"])
    doer_checker = [
        (row["role"], row["quote_type"], row["name"])
        for row in pl.read_parquet(SCHEME_MASTER_DATA_DIR / "doer_checker.parquet").iter_rows(named=True)
    ]
    industries = [
        (row["primary_industry"], row["secondary_industry"])
        for row in pl.read_parquet(SCHEME_MASTER_DATA_DIR / "industry_map.parquet").iter_rows(named=True)
    ]
    return bands, doer_checker, industries


def build_options():
    return {
        key: [option_text(value) for value in smd.options(label)]
        for key, label in OPTION_LABELS.items()
    }


def build_settings():
    settings = {}
    for key, label in SETTING_LABELS.items():
        settings[key] = iso_date(smd.field_min_date(label))
    return settings


def assert_legacy_parity(options, bands, doer_checker, industries):
    """Raw parquet rows must agree with the scheme_master_data lookups the app uses."""
    quote_types = set(options["quoteType"])
    for role, quote_type, _ in doer_checker:
        if role not in ROLES or quote_type not in quote_types:
            raise ValueError(f"doer/checker row outside the Quote Type list: {role!r}, {quote_type!r}")
    for role, quote_type in dict.fromkeys((r, q) for r, q, _ in doer_checker):
        raw = [name for r, q, name in doer_checker if (r, q) == (role, quote_type)]
        if smd.doer_checker_options(role, quote_type) != raw:
            raise ValueError(f"doer/checker order differs from scheme_master_data: {role}/{quote_type}")

    primaries = set(options["primaryIndustry"])
    for primary, _ in industries:
        if primary not in primaries:
            raise ValueError(f"secondary industry parent is not a Primary Industry: {primary!r}")
    for primary in dict.fromkeys(p for p, _ in industries):
        raw = [secondary for p, secondary in industries if p == primary]
        if smd.secondary_industry_options(primary) != raw:
            raise ValueError(f"secondary industry order differs from scheme_master_data: {primary!r}")

    scales = set(options["commissionScale"])
    intermediaries = set(options["intermediary"])
    for band in bands:
        country, intermediary = band["country"], band["intermediary"]
        if country not in scales:
            raise ValueError(f"commission band scale is not a Commission Scale: {country!r}")
        if country == NO_COMMISSION:
            if intermediary != WILDCARD:
                raise ValueError("No Commission bands must use the '*' intermediary")
        elif intermediary not in intermediaries:
            raise ValueError(f"commission band intermediary is not an Intermediary: {intermediary!r}")
    for country, intermediary in dict.fromkeys((b["country"], b["intermediary"]) for b in bands):
        raw = sorted(
            (b for b in bands if (b["country"], b["intermediary"]) == (country, intermediary)),
            key=lambda b: b["band"],
        )
        legacy = smd.commission_band(country, intermediary)
        if [(b["band"], b["rate"], b["threshold"]) for b in raw] != \
                [(b["band"], b["rate"], b["threshold"]) for b in legacy]:
            raise ValueError(f"commission bands differ from scheme_master_data: {country}/{intermediary}")


def build_snapshot():
    options = build_options()
    bands, doer_checker, industries = read_raw_rows()
    assert_legacy_parity(options, bands, doer_checker, industries)
    return {
        "schemaVersion": SCHEMA_VERSION,
        "source": {"type": "LegacyParquet", "name": SOURCE_NAME},
        "settings": build_settings(),
        "options": options,
        "doerCheckerAssignments": [
            {"role": role, "quoteType": quote_type, "name": name}
            for role, quote_type, name in doer_checker
        ],
        "secondaryIndustries": [
            {"primaryIndustry": primary, "value": value}
            for primary, value in industries
        ],
        "commissionBands": [
            {
                "commissionScale": band["country"],
                "intermediary": band["intermediary"],
                "bandNumber": band["band"],
                "rate": number_token(band["rate"]),
                "threshold": None if band["threshold"] is None else number_token(band["threshold"]),
            }
            for band in bands
        ],
    }


def build_legacy_lookups():
    """Every lookup the app can make, answered by scheme_master_data itself."""
    options = build_options()
    return {
        "settings": build_settings(),
        "options": options,
        "doerCheckerAssignments": [
            {"role": role, "quoteType": quote_type,
             "names": smd.doer_checker_options(role, quote_type)}
            for role in ROLES
            for quote_type in options["quoteType"]
        ],
        "secondaryIndustries": [
            {"primaryIndustry": primary,
             "values": smd.secondary_industry_options(primary)}
            for primary in options["primaryIndustry"]
        ],
        "commissionBands": [
            {
                "commissionScale": scale,
                "intermediary": intermediary,
                "bands": [
                    {
                        "band": band["band"],
                        "rate": number_token(band["rate"]),
                        "threshold": None if band["threshold"] is None
                        else number_token(band["threshold"]),
                    }
                    for band in smd.commission_band(scale, intermediary)
                ],
            }
            for scale in options["commissionScale"]
            for intermediary in options["intermediary"]
        ],
    }


def write_outputs(output_dir: Path) -> str:
    snapshot_bytes = canonical_json(build_snapshot())
    checksum = hashlib.sha256(snapshot_bytes).hexdigest()
    legacy_bytes = canonical_json(build_legacy_lookups())

    output_dir.mkdir(parents=True, exist_ok=True)
    (output_dir / SNAPSHOT_FILE).write_bytes(snapshot_bytes)
    (output_dir / CHECKSUM_FILE).write_bytes(f"{checksum}  {SNAPSHOT_FILE}\n".encode("ascii"))
    (output_dir / LEGACY_FILE).write_bytes(legacy_bytes)
    return checksum


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT)
    args = parser.parse_args(argv)
    checksum = write_outputs(args.output_dir)
    print(f"{SNAPSHOT_FILE} sha256={checksum}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
