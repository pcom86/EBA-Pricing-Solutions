"""Shared Initial snapshots in the save container (2026-11 polish batch).

Quotes branched from the same source dataset reference ONE immutable Initial: the save writes
it once and every quote points at it, and on load each quote gets its own copy. Two different
Initials claiming the same source dataset are refused. The golden sample has only one quote
with an Initial, so neither path was exercised before."""
import os
import sys
import _support as S

import copy
import io
import json
import zipfile


def _state_with_shared_initial():
    """Golden state with quote 2 carrying a verified copy of quote 1's Initial."""
    import core.member_lineage as ML
    state = S.golden_state()
    q1, q2 = state.quotes[0], state.quotes[1]
    l1, l2 = ML.ensure_quote_lineage(q1), ML.ensure_quote_lineage(q2)
    assert l1.get("initial_snapshot"), "precondition: golden quote 1 has no Initial"
    assert l1["source_dataset_id"] == l2["source_dataset_id"], "precondition: quotes do not share a source"
    assert not l2.get("initial_snapshot"), "precondition: golden quote 2 already has an Initial"
    l2["initial_snapshot"] = copy.deepcopy(l1["initial_snapshot"])
    assert ML.verify_initial_snapshot(q2), "precondition: copied Initial does not verify on quote 2"
    return state


def test_shared_initial_is_written_once_and_restored_per_quote():
    from dataio.state_persistence import load_state_any, save_state_bytes
    data = save_state_bytes(_state_with_shared_initial())
    z = zipfile.ZipFile(io.BytesIO(data))
    initials = [n for n in z.namelist() if n.startswith("lineage/initial/")]
    index = json.loads(z.read("lineage/index.json").decode("utf-8"))
    assert len(initials) == 1, initials
    assert len(index["initial_datasets"]) == 1, index["initial_datasets"]
    refs = [entry["initial_file"] for entry in index["quote_lineage"][:2]]
    assert refs == [initials[0], initials[0]], refs
    loaded = load_state_any(data)
    s1 = loaded.quotes[0].member_lineage["initial_snapshot"]
    s2 = loaded.quotes[1].member_lineage["initial_snapshot"]
    assert s1 == s2, "restored Initials differ"
    assert s1 is not s2 and s1["rows"] is not s2["rows"], "restored quotes share one Initial object"


def test_conflicting_initials_for_one_source_are_refused():
    import core.member_lineage as ML
    from dataio.state_persistence import save_state_bytes
    state = _state_with_shared_initial()
    snap = state.quotes[1].member_lineage["initial_snapshot"]
    assert ML._sha256_json(snap["rows"]) == snap["initial_hash"], \
        "precondition: initial_hash is not the canonical-JSON SHA-256 of the stored rows"
    snap["rows"] = list(snap["rows"])[:-1]
    snap["initial_hash"] = ML._sha256_json(snap["rows"])
    if "initial_row_count" in snap:
        snap["initial_row_count"] = len(snap["rows"])
    assert ML.verify_initial_snapshot(state.quotes[1]), "precondition: shortened Initial does not verify"
    try:
        save_state_bytes(state)
    except ValueError as exc:
        assert "conflicting Initial hashes" in str(exc), str(exc)
    else:
        raise AssertionError("two different Initials for one source dataset were saved")


if __name__ == "__main__":
    from tests.run_tests import main
    sys.exit(main(["--file", __file__]))
