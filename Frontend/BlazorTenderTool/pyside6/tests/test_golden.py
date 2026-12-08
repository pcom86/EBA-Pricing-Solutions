"""Characterisation (golden) tests. They pin what the app does TODAY with one synthetic,
committed save file (shared/test-fixtures/sample_state.ttgolden), so structural refactors of
persistence, CTR export, census validation and quote validation can prove they changed
nothing. Regenerate deliberately with:  python tests/run_tests.py --update-golden"""
import os
import sys
import _support as S

import copy
import json
import re
import time

ID_NUMBER = re.compile(r"(?<!\d)\d{13}(?!\d)")


def test_golden_sample_contains_only_synthetic_people():
    state = S.golden_state()
    people = 0
    for quote in state.quotes:
        for sheet, rows in (quote.members or {}).items():
            for row in rows:
                if row.is_blank():
                    continue
                people += 1
                assert str(row.name).startswith("Synthetic"), (sheet, row.name)
                assert str(row.member_id).startswith("SYN"), (sheet, row.member_id)
    assert people > 0, "golden sample has no members"
    assert not ID_NUMBER.search(S.canonical(state)), "a 13-digit (ID-number-like) value is in the golden sample"


def test_loaded_state_matches_golden():
    S.check_golden("state_snapshot", S.golden_state())


def test_save_load_round_trip_preserves_state():
    from dataio.state_persistence import load_state_any, save_state_bytes
    first = S.golden_state()
    second = load_state_any(save_state_bytes(first))
    S.assert_matches(json.loads(S.canonical(first)), json.loads(S.canonical(second)), "round-tripped state")


def _export(state, quote, label):
    from dataio.ctr_export import export_ctr
    path = S.scratch_dir() / f"{label}.ctr"
    export_ctr(state, quote, str(path))
    return S.workbook_cells(path)


def test_ctr_export_matches_golden():
    state = S.golden_state()
    names = []
    for qi, quote in enumerate(state.quotes):
        name = f"ctr_quote{qi + 1}"
        names.append(name)
        cells = _export(state, quote, f"{name}_a")
        if S.UPDATE_GOLDEN:
            time.sleep(1.1)                                   # let any timestamp tick over
            other = S.golden_state()
            masked = S.volatile_cells(cells, _export(other, other.quotes[qi], f"{name}_b"))
            S.write_golden(name, {"masked": masked, "cells": S.apply_mask(cells, masked)})
            continue
        golden = S.read_golden(name)
        S.assert_matches(golden["cells"], json.loads(S.canonical(S.apply_mask(cells, golden["masked"]))), name)
    S.check_golden("ctr_index", {"quotes": names})


def test_census_validation_matches_golden():
    from rules.member_data import MASTER_SHEET, validate_census
    state = S.golden_state()
    snapshot = []
    for quote in state.quotes:
        rows = copy.deepcopy((quote.members or {}).get(MASTER_SHEET) or [])
        issues = validate_census(rows, S.FIXED_DATE)
        snapshot.append({"issues": issues, "rows_after": rows})
    S.check_golden("census_validation", snapshot)


def test_quote_validation_matches_golden():
    from rules.validation import validate_quote
    state = S.golden_state()
    snapshot = [validate_quote(q.scheme, state.categories, q, include_members=True) for q in state.quotes]
    S.check_golden("quote_validation", snapshot)


if __name__ == "__main__":
    from tests.run_tests import main
    sys.exit(main(["--file", __file__]))
