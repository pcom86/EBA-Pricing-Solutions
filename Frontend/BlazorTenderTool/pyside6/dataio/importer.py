"""Tender-JSON import (extraction prompt v7) -> the app model.

The JSON is a flat `category_tiles` array: one tile per (product x category), tiles of a
member group sharing a `category_name`, with `lsdb_type`/`ci_type` at tile top level. We
turn the distinct category names into the scheme's category spine, tick each tile's
product into its category, and build that cell's benefit fields from the tile's `fields`.
Tender/client metadata, quote variations, assumptions and review items are kept for the
in-app summary dashboard. Pure (no Qt)."""
import json
from dataclasses import dataclass, field
from datetime import date
from typing import Dict, List, Optional

from core.models import SchemeInputs
from core.categories import CategorySet
from core.quote import Quote
from core.coerce import parse_date, as_bool
from core.constants import MAX_QUOTES
import products
from products import rules
from benefits import benefit_details as BD
import re


@dataclass
class TenderImport:
    scheme: SchemeInputs
    category_names: List[str]
    allocations: List[dict]      # {code, variant, category_name, object}
    quote_variations: List[dict]
    summary: dict
    skipped: List[str]


def _get(d, *path, default=None):
    cur = d
    for p in path:
        if isinstance(cur, dict) and p in cur:
            cur = cur[p]
        else:
            return default
    return cur


_JSON_TYPE_NAMES = {dict: "an object", list: "an array", str: "a string", bool: "true/false",
                    int: "a number", float: "a number", type(None): "null"}


def _json_type(value) -> str:
    return _JSON_TYPE_NAMES.get(type(value), type(value).__name__)


def _mapping(value, where: str) -> dict:
    """A JSON object (missing/null -> {}). Raises ValueError naming the offending key."""
    if value is None or (not value and isinstance(value, (str, list))):
        return {}   # legacy tolerance: "", [] and null all meant "absent"
    if not isinstance(value, dict):
        raise ValueError(f"'{where}' must be a JSON object, but it is {_json_type(value)}.")
    return value


def _list_of_mappings(value, where: str) -> List[dict]:
    """A JSON array of objects (missing/null -> []). Raises ValueError naming the entry."""
    if value is None or (not value and isinstance(value, (str, dict))):
        return []   # legacy tolerance: "", {} and null all meant "absent"
    if not isinstance(value, list):
        raise ValueError(f"'{where}' must be a JSON array, but it is {_json_type(value)}.")
    bad = [i for i, item in enumerate(value) if not isinstance(item, dict)]
    if bad:
        more = f" ({len(bad)} invalid entries in total)" if len(bad) > 1 else ""
        raise ValueError(f"Every entry of '{where}' must be a JSON object; entry #{bad[0] + 1} "
                         f"is {_json_type(value[bad[0]])}{more}.")
    return value


def _list_of_any(value, where: str) -> list:
    """A JSON array (missing/null -> [], a lone string -> [string])."""
    if value is None or (not value and isinstance(value, (str, dict))):
        return []
    if isinstance(value, str):
        return [value]
    if not isinstance(value, list):
        raise ValueError(f"'{where}' must be a JSON array, but it is {_json_type(value)}.")
    return value


def _quote_ids(value, where: str) -> List[int]:
    """Normalise suggested_quote_ids to unique positive ints, in order. Accepts [1, 2],
    ["1", "2"], "1,2", 1 or 2.0. Previously string ids silently matched no quote at all."""
    if value is None or value == "":
        return []
    if isinstance(value, str):
        items = [p for p in re.split(r"[\s,;]+", value) if p]
    elif isinstance(value, list):
        items = value
    else:
        items = [value]
    out: List[int] = []
    for item in items:
        number = None
        if isinstance(item, bool):
            number = None
        elif isinstance(item, int):
            number = item
        elif isinstance(item, float) and item.is_integer():
            number = int(item)
        elif isinstance(item, str) and item.strip().isdigit():
            number = int(item.strip())
        if number is None or number < 1:
            raise ValueError(f"'{where}' must contain quote numbers (1, 2, ...); got {item!r}.")
        if number not in out:
            out.append(number)
    return out


def _validated_tiles(value) -> List[dict]:
    tiles = _list_of_mappings(value, "category_tiles")
    out = []
    for i, tile in enumerate(tiles):
        product = tile.get("product")
        if product is not None and not isinstance(product, str):
            raise ValueError(f"category_tiles entry #{i + 1}: 'product' must be text, "
                             f"but it is {_json_type(product)}.")
        if "suggested_quote_ids" in tile:
            tile = dict(tile)
            tile["suggested_quote_ids"] = _quote_ids(
                tile["suggested_quote_ids"], f"category_tiles[{i + 1}].suggested_quote_ids")
        out.append(tile)
    return out


def import_tender_json(text: str) -> TenderImport:
    """Parse and validate an extraction-prompt-v7 tender JSON.

    Raises:
        ValueError: invalid JSON or an unexpected shape. The message names the offending key
            and entry so it can be shown to the user as-is.
    """
    try:
        root = json.loads(text)
    except json.JSONDecodeError as e:
        raise ValueError(f"Could not parse JSON: {e}") from e
    if not isinstance(root, dict):
        raise ValueError("Top-level JSON must be an object.")

    meta = _mapping(root.get("tender_metadata"), "tender_metadata")
    client = _mapping(root.get("client"), "client")
    tiles = _validated_tiles(root.get("category_tiles"))
    variations = _list_of_mappings(root.get("quote_variations_requested"), "quote_variations_requested")

    scheme = SchemeInputs()
    scheme.scheme_name = str(client.get("name") or client.get("fund_name") or meta.get("tender_name") or "")
    scheme.broker = str(_get(meta, "broker", "company") or _get(meta, "broker", "name") or "")
    scheme.country = str(client.get("country") or "")
    scheme.industry = str(client.get("industry_primary") or client.get("industry") or "")
    scheme.secondary_industry = str(client.get("industry_secondary") or "")
    d = parse_date(meta.get("renewal_date")) or parse_date(meta.get("due_date"))
    if d:
        scheme.commencement = d
        scheme.calc_date = d
    else:
        scheme.commencement = date.today()
        scheme.calc_date = date.today()

    # categories in first-seen order
    cat_order: List[str] = []
    for t in tiles:
        name = str(t.get("category_name") or "").strip() or "Category"
        if name not in cat_order:
            cat_order.append(name)

    allocations, skipped = tiles_to_allocations(tiles)

    summary = {
        "metadata": meta,
        "client": client,
        "underwriting_terms": _mapping(root.get("underwriting_terms"), "underwriting_terms"),
        "rate_basis": _mapping(root.get("rate_basis"), "rate_basis"),
        "quote_variations": variations,
        "assumptions_applied": _list_of_any(root.get("assumptions_applied"), "assumptions_applied"),
        "human_review_required": _list_of_any(root.get("human_review_required"), "human_review_required"),
        "out_of_scope_notes": _list_of_any(root.get("out_of_scope_notes"), "out_of_scope_notes"),
        "confidence_summary": _mapping(root.get("confidence_summary"), "confidence_summary"),
        "tiles": tiles,
        "category_order": cat_order,
    }
    return TenderImport(scheme, cat_order, allocations, variations, summary, skipped)


def _detail_from_tile(code: str, tile: dict):
    """Build a benefit_details object (the rich GIP/TIP/Extended-FC editor model) from a
    tile, for the one field the tender-extraction JSON contract is confirmed to carry today.
    2026-09-09 (OpenItems #6): Extended Family Cover's tile-level 'parents' boolean maps onto
    ExtFCBenefit.ext_parents_selected ("Yes"/"No") — the real, exported, UI-editable field
    (dataio/ctr_export.py's _EXTFC_BD column 246). The old flat ExtendedFamilyCategory.parents
    field this replaced was confirmed dead on every path (see extended_family.py docstring)
    and has been removed.

    Deliberately NOT extended to Extended FC's other 7 rich fields (ext_other_fam_selected,
    proportion_males, average_annual_salary, both dist-available flags, both age-band
    tables) or to GIP/TIP's benefit_details at all — no tile-level JSON key for any of those
    is evidenced anywhere in this codebase (no extraction-prompt/schema file exists here to
    consult), so wiring them now would mean guessing key names with zero basis. That larger
    gap is OpenItems #5's scope, not this one. Returns None when there is nothing to carry
    for this (product, tile) combination — callers must treat None as "no detail object",
    not construct one anyway."""
    if code != "Extended Family Cover":
        return None
    f = tile.get("fields", {}) or {}
    if "parents" not in f:
        return None
    d = BD.new_detail(code)      # a fresh, fully-defaulted ExtFCBenefit
    d.ext_parents_selected = "Yes" if as_bool(f.get("parents")) else "No"
    return d


def tiles_to_allocations(tiles):
    """Resolve raw category tiles into allocation records {code, variant, category_name,
    object, detail}. `detail` is a benefit_details object (or None) — see _detail_from_tile().
    Returns (allocations, skipped_product_names). Pure — no state."""
    allocations, skipped = [], []
    for t in tiles:
        res = products.resolve(t.get("product"))
        prod, alias_variant = res if isinstance(res, tuple) else (res, None)
        if prod is None:
            skipped.append(str(t.get("product")))
            continue
        variant = rules.variant_from(t, default=None) or alias_variant
        obj = prod.from_tile(t)
        if hasattr(obj, "variant") and variant:
            obj.variant = variant
        allocations.append({"code": prod.code, "variant": variant,
                            "category_name": str(t.get("category_name") or "").strip() or "Category",
                            "quote_ids": list(t.get("suggested_quote_ids") or []),
                            "object": obj,
                            "detail": _detail_from_tile(prod.code, t)})
    return allocations, skipped


def import_from_tiles(tiles):
    """Build a minimal TenderImport from stored summary tiles — used to re-open the
    allocation form for re-allocation without re-parsing the original JSON."""
    allocations, skipped = tiles_to_allocations(tiles)
    order = []
    for a in allocations:
        if a["category_name"] not in order:
            order.append(a["category_name"])
    from core.models import SchemeInputs
    return TenderImport(SchemeInputs(), order, allocations, [], {}, skipped)


def apply_scheme_and_quotes(state, imp: TenderImport) -> None:
    """Set the scheme (per quote), one quote per requested variation, the summary, and the
    category spine (named after the extracted categories, but with NO products allocated yet).
    The human then assigns the extracted categories to slots in the allocation form; that step
    (apply_quote_assignments) ticks the products in. Leaving the slots here means cancelling the
    form still leaves a sensible, empty category spine rather than nothing."""
    state.categories = CategorySet()
    for name in imp.category_names:
        state.categories.add(name)
    base = Quote(name="Quote 1")
    base.scheme = imp.scheme
    n = max(1, min(MAX_QUOTES, len(imp.quote_variations) or 1))
    quotes = [base]
    for i in range(1, n):
        quotes.append(base.duplicate(f"Quote {i + 1}"))
    for i, q in enumerate(quotes):
        label = ""
        if i < len(imp.quote_variations):
            label = str(imp.quote_variations[i].get("label") or "").strip()
        q.name = label or f"Quote {i + 1}"
        q.scheme.quote_number = i + 1
    state.quotes = quotes
    state.active = 0
    state.summary = imp.summary


def suggested_assignment(imp: TenderImport):
    """The extraction's suggested mapping, which the form pre-fills but the user can change.
    Returns (n_slots, slot_of_tile, variant_of_product):
      n_slots          — one slot per distinct extracted category, in first-seen order
      slot_of_tile     — for each allocation (tile), the slot index its category maps to
      variant_of_product — the inferred variant per product (first seen)."""
    names = list(imp.category_names)
    idx_of = {name: i for i, name in enumerate(names)}
    slot_of_tile = [idx_of.get(a["category_name"]) for a in imp.allocations]
    variant_of_product = {}
    for a in imp.allocations:
        if a["variant"] and a["code"] not in variant_of_product:
            variant_of_product[a["code"]] = a["variant"]
    return len(names), slot_of_tile, variant_of_product


def apply_assignments(state, imp: TenderImport, n_slots, slot_of_tile,
                      variant_of_product=None, create_slots=True, quotes=None) -> None:
    """Fill the tool from the user's slot assignments. `slot_of_tile[i]` is the target slot
    index (0-based) for allocation i, or None to skip it. Slots are named after the extracted
    category whose tiles land in them. In import mode (create_slots=True) the category spine is
    (re)built with n_slots slots and every quote gets the structure; in re-allocate mode the
    existing slots are reused and only `quotes` (default: the active quote) are changed. Pure —
    no Qt."""
    from copy import deepcopy
    variant_of_product = variant_of_product or {}
    allocs = imp.allocations

    # name each slot after the first extracted category assigned to it
    slot_name = {}
    for i, a in enumerate(allocs):
        s = slot_of_tile[i]
        if s is not None and s not in slot_name:
            slot_name[s] = a["category_name"]

    if create_slots:
        state.categories = CategorySet()
        for s in range(n_slots):
            state.categories.add(slot_name.get(s) or f"Category {s + 1}")
        slot_code = state.categories.codes()                 # index -> code, in creation order
    else:
        cats = state.categories.items
        slot_code = [c.code for c in cats]
        # let re-allocation rename a slot to the category that now lands in it
        for s, name in slot_name.items():
            if 0 <= s < len(cats):
                state.categories.rename(cats[s].code, name)

    targets = quotes if quotes is not None else state.quotes
    products_in_play = {a["code"] for a in allocs}
    for q in targets:
        # clear any existing allocation/benefits for the products we're assigning
        for code in products_in_play:
            for cat in list(q.allocation.get(code, set())):
                q.set_allocated(code, cat, False)
            q.benefits.pop(code, None)
        # apply the assignments
        for i, a in enumerate(allocs):
            s = slot_of_tile[i]
            if s is None or not (0 <= s < len(slot_code)):
                continue
            code = a["code"]
            cat_code = slot_code[s]
            variant = variant_of_product.get(code) or a["variant"]
            if variant:
                q.set_variant(code, variant)
            q.set_allocated(code, cat_code, True)
            obj = deepcopy(a["object"])                      # independent copy per quote
            if hasattr(obj, "variant") and variant:
                obj.variant = variant
            q.benefits.setdefault(code, {})[cat_code] = obj
            if a.get("detail") is not None:                   # rich editor data (e.g. Ext FC)
                q.benefit_details.setdefault(code, {})[cat_code] = deepcopy(a["detail"])

    # extracted-name -> assigned slot code, for the Summary cross-reference
    name_to_code = {}
    for i, a in enumerate(allocs):
        s = slot_of_tile[i]
        if s is not None and 0 <= s < len(slot_code):
            name_to_code.setdefault(a["category_name"], slot_code[s])
    if state.summary is not None:
        state.summary["name_to_code"] = name_to_code


def suggested_quote_matrix(imp: TenderImport, n_quotes: int):
    """Per-quote suggested allocation, pre-filled from each tile's suggested_quote_ids.
    Returns (n_slots, slot_by_quote, variant_of_product), where slot_by_quote[qi] is a list
    parallel to imp.allocations giving each tile's slot index for quote qi (or None = not in
    that quote). Quotes are 1-based in the tender (quote id = qi + 1). A tile with no
    suggested_quote_ids defaults into every quote."""
    names = list(imp.category_names)
    idx_of = {name: i for i, name in enumerate(names)}
    slot_by_quote = []
    for qi in range(n_quotes):
        qid = qi + 1
        per = []
        for a in imp.allocations:
            qids = a.get("quote_ids") or []
            include = (qid in qids) if qids else True
            per.append(idx_of.get(a["category_name"]) if include else None)
        slot_by_quote.append(per)
    variant_by_quote = []
    for _qi in range(n_quotes):
        vm = {}
        for a in imp.allocations:
            if a["variant"]:
                vm.setdefault(a["code"], a["variant"])
        variant_by_quote.append(vm)
    return len(names), slot_by_quote, variant_by_quote


def apply_quote_assignments(state, imp: TenderImport, n_slots, slot_by_quote,
                            variant_by_quote=None) -> None:
    """Fill the tool from a PER-QUOTE assignment matrix. `slot_by_quote[qi][i]` is the target
    slot index for allocation i in quote qi (or None = leave that product out of that quote).
    `variant_by_quote[qi]` is an optional {product_code -> variant_key} for that quote (so a
    product can be e.g. standalone in one quote and accelerator in another). Rebuilds the
    category spine with n_slots slots and sets each quote independently. Pure — no Qt."""
    from copy import deepcopy
    allocs = imp.allocations

    slot_name = {}
    for per in slot_by_quote:
        for i, s in enumerate(per):
            if s is not None and s not in slot_name and i < len(allocs):
                slot_name[s] = allocs[i]["category_name"]

    state.categories = CategorySet()
    for s in range(n_slots):
        state.categories.add(slot_name.get(s) or f"Category {s + 1}")
    slot_code = state.categories.codes()

    products_in_play = {a["code"] for a in allocs}
    for qi, q in enumerate(state.quotes):
        per = slot_by_quote[qi] if qi < len(slot_by_quote) else []
        vm = variant_by_quote[qi] if (variant_by_quote and qi < len(variant_by_quote)) else {}
        q.locked = {}                     # tender-locked cells are rebuilt from this assignment
        for code in products_in_play:
            for cat in list(q.allocation.get(code, set())):
                q.set_allocated(code, cat, False)
            q.benefits.pop(code, None)
        for i, a in enumerate(allocs):
            s = per[i] if i < len(per) else None
            if s is None or not (0 <= s < len(slot_code)):
                continue
            code = a["code"]
            cat_code = slot_code[s]
            variant = vm.get(code) or a["variant"]
            if variant:
                q.set_variant(code, variant)
            q.set_allocated(code, cat_code, True)
            q.locked.setdefault(code, set()).add(cat_code)     # allocated from the tender -> locked
            obj = deepcopy(a["object"])
            if hasattr(obj, "variant") and variant:
                obj.variant = variant
            q.benefits.setdefault(code, {})[cat_code] = obj
            if a.get("detail") is not None:                   # rich editor data (e.g. Ext FC)
                q.benefit_details.setdefault(code, {})[cat_code] = deepcopy(a["detail"])

    name_to_code = {}
    for per in slot_by_quote:
        for i, s in enumerate(per):
            if s is not None and 0 <= s < len(slot_code) and i < len(allocs):
                name_to_code.setdefault(allocs[i]["category_name"], slot_code[s])
    if state.summary is not None:
        state.summary["name_to_code"] = name_to_code


def apply_to_state(state, imp: TenderImport) -> None:
    """Convenience: apply the scheme/quotes AND the extraction's suggested allocation in one
    shot (used by tests and any non-interactive path). The interactive UI instead calls
    apply_scheme_and_quotes() then apply_assignments() with the user's choices."""
    state.scheme = imp.scheme
    apply_scheme_and_quotes(state, imp)
    state.scheme = imp.scheme
    n_slots, slot_of_tile, variant_of_product = suggested_assignment(imp)
    apply_assignments(state, imp, n_slots, slot_of_tile, variant_of_product,
                      create_slots=True, quotes=state.quotes)


# --- a small RFG-shaped sample (extraction prompt v7) for "Load sample" ---
SAMPLE_JSON = json.dumps({
    "tender_metadata": {
        "subject_line": "RFG Foods renewal", "tender_name": "RFG Foods (Pty) Ltd",
        "broker": {"name": None, "company": "NBC Holdings"},
        "renewal_date": "2026-03-01", "is_new_scheme": False,
    },
    "client": {"name": "RFG Foods (Pty) Ltd", "industry_primary": "Manufacturing",
               "industry_secondary": "Food manufacturer", "country": "South Africa",
               "fund_name": "NURF: RFG Foods (Pty) Ltd"},
    "quote_variations_requested": [
        {"id": 1, "label": "Quote 1", "description": "Current structure; GLA conversion Yes; cover extended beyond NRD."},
        {"id": 2, "label": "Quote 2", "description": "A/B sub-variants on conversion and PHI waiting period; funeral scales R20 000 / R30 000."},
    ],
    "category_tiles": [
        {"tile_id": "T01", "product": "GLA", "category_name": "Category A",
         "fields": {"cover_type": "Multiple", "benefit_multiple": 3, "nra": 63, "include_conversion_option": True}},
        {"tile_id": "T02", "product": "LSDB", "category_name": "Category A", "lsdb_type": "Accelerator",
         "fields": {"cover_type": "Multiple", "benefit_multiple": 3, "waiting_period": 6, "nra": 63}},
        {"tile_id": "T03", "product": "FC", "category_name": "Category A",
         "fields": {"primary_insured_person": 20000, "insured_spouse": 20000}},
        {"tile_id": "T04", "product": "GLA", "category_name": "Category B",
         "fields": {"cover_type": "Multiple", "benefit_multiple": 3, "nra": 65, "include_conversion_option": True,
                    "include_cover_to_continue": True, "ctc_definition": "Other disability"}},
        {"tile_id": "T05", "product": "GIP", "category_name": "Category B",
         "fields": {"nra": 65, "escalation_type": "Escalation: smaller of CPI and", "escalation_pct": 5,
                    "waiting_period": "6 months"}},
        {"tile_id": "T06", "product": "FC", "category_name": "Category B",
         "fields": {"primary_insured_person": 20000}},
        {"tile_id": "T07", "product": "GLA", "category_name": "Other members",
         "fields": {"cover_type": "Multiple", "benefit_multiple": 3, "nra": 63}},
        {"tile_id": "T08", "product": "FC", "category_name": "Other members",
         "fields": {"primary_insured_person": 20000}},
    ],
    "assumptions_applied": [
        {"tile_id": "T05", "field": "escalation", "rule_applied": "lesser of 5% or CPI",
         "value_assumed": "smaller of CPI and 5%", "reason": "expressed as lesser-of"},
        {"tile_id": "T01", "field": "cover_net_of_tax", "rule_applied": "default", "value_assumed": "false",
         "reason": "not stated"},
    ],
    "human_review_required": [
        {"tile_id": "T01", "issue": "GLA conversion differs by sub-variant", "category": "broker-ambiguity",
         "blocking": False, "detail": "Quote 1A Yes / Quote 2A No — confirm before pricing."},
        {"tile_id": None, "issue": "Member data category eligibility", "category": "missing-document",
         "blocking": False, "detail": "Confirm A/D/E/F vs B assignment against the data sheet."},
    ],
    "confidence_summary": {"overall_confidence": "high", "rationale": "Most fields explicit."},
}, indent=2)
