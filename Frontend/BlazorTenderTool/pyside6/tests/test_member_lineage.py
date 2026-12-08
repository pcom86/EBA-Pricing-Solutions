"""Member-lineage characterisation. Before audit S4 no test touched core.member_lineage
directly; lineage was only checked indirectly through the golden save file. This pins:
  * every event the three append_* functions produce (full dict, key order, no-op and error
    paths, whether a failing call still creates the quote's lineage);
  * verify_change_events on a valid stream of every operation and on single-field mutations;
  * the Initial / Final hashes of the golden member book (these are stored in save files).
ids and timestamps are made deterministic by patching core.member_lineage.new_id and
utc_now_text for the duration of each scenario.
Regenerate deliberately with:  python tests/run_tests.py --update-golden -k member_lineage"""
import os
import sys
import _support as S

import contextlib
import copy
import datetime as dt
import json

FIXED_NOW = "2026-03-01T00:00:00+00:00"


@contextlib.contextmanager
def deterministic(module):
    """Patch new_id / utc_now_text on `module` with a fresh counter (restored afterwards)."""
    counter = [0]

    def fake_new_id(*args, **kwargs):
        counter[0] += 1
        return "_".join([str(a) for a in args] + [f"{counter[0]:06d}"])

    saved = (module.new_id, module.utc_now_text)
    module.new_id, module.utc_now_text = fake_new_id, (lambda: FIXED_NOW)
    try:
        yield
    finally:
        module.new_id, module.utc_now_text = saved


class Holder:
    """Minimal quote stand-in: lineage functions only use .member_lineage."""

    def __init__(self, lineage=None):
        self.member_lineage = copy.deepcopy(lineage) if lineage is not None else {}


def ordered(value):
    """JSON text preserving dict key order (key order is part of the stored event format)."""
    return json.dumps(value, ensure_ascii=False, default=repr)


def call(module, fn_name, holder, kwargs):
    """(outcome, lineage-after) for one append call. outcome is ('ok', returned) or
    ('raised', type, message)."""
    try:
        result = ("ok", getattr(module, fn_name)(holder, **copy.deepcopy(kwargs)))
    except Exception as exc:  # error parity is part of the contract
        result = ("raised", type(exc).__name__, str(exc))
    return result, copy.deepcopy(holder.member_lineage)


def append_cases(module):
    """(label, function, kwargs) covering every branch of the three append functions."""
    A, R, E = module.DECISION_ACCEPTED, module.DECISION_REJECTED, module.DECISION_EDITED
    cell = dict(sheet_name="Member Data", member_row_id="row_1", field_name="salary",
                previous_value=1000.0, final_value=2000.0)
    sugg = dict(sheet_name="Member Data", member_row_id="row_1", field_name="gender", current_value="m",
                suggested_value="M", final_value="M", decision=A, suggestion_source="rules")
    cases = [
        ("cell/basic", "append_change_event", cell),
        ("cell/noop_equal", "append_change_event", {**cell, "final_value": 1000.0}),
        ("cell/noop_none", "append_change_event", {**cell, "previous_value": None, "final_value": None}),
        ("cell/padded_ids", "append_change_event", {**cell, "member_row_id": " row_2 ", "field_name": " dob ",
                                                     "sheet_name": " Member Data - GLA "}),
        ("cell/date_values", "append_change_event", {**cell, "previous_value": dt.date(1980, 1, 2),
                                                      "final_value": dt.date(1981, 2, 3)}),
        ("cell/all_optional", "append_change_event", {**cell, "operation": "custom_op", "decision": "edited",
                                                       "change_source": 7, "suggested_value": 1500,
                                                       "suggestion_source": 5, "rule_version": 2.0,
                                                       "model_version": "m1", "confidence": "0.75",
                                                       "event_metadata": {"k": [1, 2]}}),
        ("cell/bad_confidence", "append_change_event", {**cell, "confidence": "high"}),
        ("cell/missing_row", "append_change_event", {**cell, "member_row_id": "  "}),
        ("cell/missing_field", "append_change_event", {**cell, "field_name": None}),
        ("cell/missing_sheet", "append_change_event", {**cell, "sheet_name": ""}),
        ("cell/missing_all", "append_change_event", {**cell, "member_row_id": "", "field_name": "", "sheet_name": ""}),
        ("sugg/accepted", "append_suggestion_decision_event", sugg),
        ("sugg/rejected_equal", "append_suggestion_decision_event", {**sugg, "decision": R, "final_value": "m"}),
        ("sugg/edited_all", "append_suggestion_decision_event", {**sugg, "decision": E, "rule_version": 3,
                                                                  "reason": 99, "model_version": None,
                                                                  "confidence": 1}),
        ("sugg/bad_decision", "append_suggestion_decision_event", {**sugg, "decision": "maybe"}),
        ("sugg/none_decision", "append_suggestion_decision_event", {**sugg, "decision": None}),
        ("sugg/missing_row", "append_suggestion_decision_event", {**sugg, "member_row_id": None}),
        ("sugg/missing_field", "append_suggestion_decision_event", {**sugg, "field_name": " "}),
        ("sugg/missing_sheet", "append_suggestion_decision_event", {**sugg, "sheet_name": None}),
        ("sugg/bad_confidence", "append_suggestion_decision_event", {**sugg, "confidence": "x"}),
    ]
    for op in sorted(module.STRUCTURAL_OPERATIONS):
        cases += [
            (f"struct/{op}/bare", "append_structural_event", {"operation": op}),
            (f"struct/{op}/full", "append_structural_event",
             {"operation": op, "sheet_name": "Member Data", "member_row_id": " row_9 ", "row_origin": 3,
              "source_sheet": "Member Data", "source_quote_dataset_id": "quote_x",
              "affected_member_row_ids": ["a", " a ", "", None, "b", "row_9"],
              "metadata": {"extra": 1, "row_origin": "override"}}),
        ]
    cases += [
        ("struct/bad_operation", "append_structural_event", {"operation": "cell_change"}),
        ("struct/row_not_in_affected", "append_structural_event",
         {"operation": module.OPERATION_ROW_REMOVED, "member_row_id": "z", "affected_member_row_ids": ("a",)}),
    ]
    return cases


def run_append_matrix(module):
    out = {}
    for label, fn_name, kwargs in append_cases(module):
        for start in ("fresh", "existing"):
            with deterministic(module):
                holder = Holder()
                if start == "existing":
                    module.ensure_quote_lineage(holder)
                outcome, lineage = call(module, fn_name, holder, kwargs)
            out[f"{label}/{start}"] = ordered({"outcome": outcome, "lineage": lineage})
    return out


def valid_stream(module):
    """A lineage holding one valid event of every operation."""
    with deterministic(module):
        holder = Holder()
        module.append_change_event(holder, sheet_name="Member Data", member_row_id="r1", field_name="salary",
                                   previous_value=1.0, final_value=2.0)
        module.append_suggestion_decision_event(holder, sheet_name="Member Data", member_row_id="r1",
                                                field_name="gender", current_value="m", suggested_value="M",
                                                final_value="M", decision=module.DECISION_ACCEPTED,
                                                suggestion_source="rules")
        for op in (module.OPERATION_ROW_ADDED, module.OPERATION_ROW_REMOVED, module.OPERATION_DUPLICATE_ROW_REMOVED):
            module.append_structural_event(holder, operation=op, sheet_name="Member Data", member_row_id=f"{op}_r")
        for op in (module.OPERATION_SHEET_CLEARED, module.OPERATION_SHEET_IMPORTED):
            module.append_structural_event(holder, operation=op, sheet_name="Member Data",
                                           affected_member_row_ids=["r1", "r2"])
        module.append_structural_event(holder, operation=module.OPERATION_SHEET_DERIVED,
                                       sheet_name="Member Data - GLA", source_sheet="Member Data",
                                       affected_member_row_ids=["r1"])
        module.append_structural_event(holder, operation=module.OPERATION_MEMBER_BOOK_COPIED,
                                       source_quote_dataset_id="quote_src")
    return holder.member_lineage


MUTATION_VALUES = (None, "", " ", "x", 5, 0, [], {}, ["a", "a"], ["a", ""], ["a", "b"], "bogus_op")


def mutations(lineage, module):
    """(label, mutated lineage) - single changes to a valid stream."""
    out = [("valid", copy.deepcopy(lineage))]
    changes = lineage["changes"]
    for i, event in enumerate(changes):
        op = event["operation"]
        for key in list(event):
            m = copy.deepcopy(lineage); del m["changes"][i][key]
            out.append((f"{i}:{op}/drop:{key}", m))
            for v in MUTATION_VALUES:
                m = copy.deepcopy(lineage); m["changes"][i][key] = copy.deepcopy(v)
                out.append((f"{i}:{op}/set:{key}={v!r}", m))
        for key in ("affected_member_row_ids", "source_sheet", "source_quote_dataset_id"):
            for v in MUTATION_VALUES:
                m = copy.deepcopy(lineage); m["changes"][i]["metadata"][key] = copy.deepcopy(v)
                out.append((f"{i}:{op}/meta:{key}={v!r}", m))
        m = copy.deepcopy(lineage); m["changes"][i] = "not a dict"
        out.append((f"{i}:{op}/not_dict", m))
        if i:
            m = copy.deepcopy(lineage); m["changes"][i]["event_id"] = changes[0]["event_id"]
            out.append((f"{i}:{op}/duplicate_id", m))
    for key in ("quote_dataset_id", "source_dataset_id"):
        m = copy.deepcopy(lineage); m[key] = "other"
        out.append((f"lineage/{key}_changed", m))
    for v in (None, {}, "x"):
        m = copy.deepcopy(lineage); m["changes"] = v
        out.append((f"lineage/changes={v!r}", m))
    return out


def verify_outcome(module, lineage):
    holder = Holder(lineage)
    try:
        with deterministic(module):
            return ("ok", module.verify_change_events(holder))
    except Exception as exc:  # error parity is part of the contract
        return ("raised", type(exc).__name__, str(exc))


def run_verify_matrix(module):
    return {label: verify_outcome(module, lin) for label, lin in mutations(valid_stream(module), module)}


def run_hashes(module):
    from rules.member_data import MASTER_SHEET
    state = S.golden_state()
    out = {}
    for qi, q in enumerate(state.quotes):
        out[f"q{qi + 1}/rows"] = module.hash_member_rows((q.members or {}).get(MASTER_SHEET) or [])
        out[f"q{qi + 1}/book"] = module.hash_member_book(q.members or {})
    out["empty/rows"] = module.hash_member_rows([])
    out["empty/book"] = module.hash_member_book({})
    return out


def test_append_events_match_golden():
    import core.member_lineage as ML
    S.check_golden("lineage_append_matrix", run_append_matrix(ML))


def test_verify_change_events_match_golden():
    import core.member_lineage as ML
    result = run_verify_matrix(ML)
    assert result["valid"] == ("ok", True), result["valid"]
    S.check_golden("lineage_verify_matrix", result)


def test_member_hashes_match_golden():
    import core.member_lineage as ML
    S.check_golden("lineage_hashes", run_hashes(ML))


if __name__ == "__main__":
    from tests.run_tests import main
    sys.exit(main(["--file", __file__]))
