"""Shared validation helpers and the tunable numeric bounds used across products.
Every product's field rules are built from these, so they behave consistently and
the ranges are changed in ONE place.

2026-09-08 UPDATE: check_nra() was rewritten to use list-membership validation backed by
rules/category_master_data.py instead of a hardcoded NRA_MIN/MAX=40/75 range, which had no
basis anywhere in the live Combined Tech Tool (confirmed via direct xlwings inspection — see
tender_tool_category_master.xlsx's OpenItems #1). The TT enforces NRA as a strict LIST
(55-65 plus a literal 'Custom' sentinel; GIP/TIP has its own 55/60-65 + 'Custom NRA' list),
not a typed numeric range. When 'Custom'/'Custom NRA' is selected, NRA is business-confirmed
to be sourced elsewhere — per-member NRA on the GLA/FC/GIP/TIP member sheets, or for
Spouse-GLA/Spouse-LSDB specifically, that same member's own GLA-sheet NRA value (OpenItems
#15) — so no numeric check applies to the category-level field itself in that case.

Also removed 2026-09-08 (confirmed dead via full-codebase grep across every products/*.py
file before removal — zero call sites found anywhere):
    check_cover_type() / ALLOWED_COVER_TYPES  — never called by any product.
    check_pct() / PCT_MIN / PCT_MAX           — never called by any product.
    NRA_MIN / NRA_MAX                          — superseded by the list-membership check above.

KNOWN COUPLED CHANGE: products/gip.py and products/tip.py must pass giptip=True to
check_nra() (they currently call it with no giptip argument, which would validate GIP/TIP's
NRA against the wrong list — the main 55-65 list, not GIP/TIP's own 55,60-65 list — once this
file lands). Both are included as DEV copies alongside this file.

SEPARATELY FLAGGED, NOT FIXED HERE: ui/benefit_model.py's setData() and ui/detail_page.py's
_pull_flat() currently pass ANY 'num'-kind field's value through as_num(), which silently
converts the literal 'Custom'/'Custom NRA' selection to None — meaning a user cannot actually
select and retain 'Custom' NRA today at the UI layer at all. This is a real, separate bug in
those two UI files, scoped as the next item after this one, not fixed in this pass.
"""
from core.models import Issue
import orb_details as OrbDetails
import orb_master_data
from rules import category_master_data as CMD
from benefits import benefit_details as BD

# --- tunable bounds (CONFIRM against the business) ---------------------------
BENEFIT_MULTIPLE_MAX = 10.0


def check_benefit_multiple(code, c, i, attr="benefit_multiple", cover_type_attr=None, maximum=None):
    v = getattr(c, attr, None)
    mx = BENEFIT_MULTIPLE_MAX if maximum is None else maximum
    if cover_type_attr is not None:
        if getattr(c, cover_type_attr, None) != "Multiple":
            # cover comes from member data / age bands -> a multiple must not be captured
            # 2026-10-06 FIX: locked (enabled_when = cover_type_uses_multiple) -> not validated; the old warning was unactionable.
            return []
        if v is None:
            return [Issue(code, attr, i, "Required when cover type is Multiple.")]
    elif v is None:
        return [Issue(code, attr, i, "Benefit multiple is required.")]
    if v is None:
        return []
    if not (0 < v <= mx):
        return [Issue(code, attr, i, f"Must be between 0 and {mx:g}.")]
    return []


def check_amount(code, c, i, attr, label, required=False, minimum=None, maximum=None, soft=False,
                 floor_inclusive=False):
    """2026-09-30 (defaults audit): added floor_inclusive (default False, preserving every
    existing caller's behaviour unchanged). TT-confirmed via direct xlwings inspection of
    'Family Cover - Benefits'!C11 (Parents Cover): its live Data Validation is
    Type=1 (whole number), Formula1=0 - Excel's single-operand whole-number validation
    treats that as an INCLUSIVE minimum (0 is a valid, unflagged value; no conditional
    formatting error-highlights it either). This directly conflicted with FC's new
    TT-audited default of parents_cover=0 immediately tripping this exclusive-floor check
    on every fresh category. Scoped as an opt-in parameter rather than changing the
    default floor behaviour globally, since every other current caller (7 products' own
    maximum_cover checks, plus FC's other 6 minimum=0 amount fields) has NOT been
    individually re-verified against the live TT for this same inclusive-vs-exclusive
    question - only parents_cover has direct evidence, so only it should change."""
    v = getattr(c, attr, None)
    if v is None:
        return [Issue(code, attr, i, f"{label} is required.")] if required else []
    floor = 0 if minimum is None else minimum
    below_floor = (v < floor) if floor_inclusive else (v <= floor)
    if below_floor:
        cmp_word = "less than" if floor_inclusive else "greater than"
        return [Issue(code, attr, i, f"{label} must be {cmp_word} {floor:,.0f}."
                      if not floor_inclusive else f"{label} must not be less than {floor:,.0f}.")]
    if maximum is not None and v > maximum:
        if soft:                                   # non-standard, keep the doer aware (warn only)
            return [Issue(code, attr, i,
                          f"Above the usual maximum of {maximum:,.0f} — non-standard, confirm before pricing.",
                          "warn")]
        return [Issue(code, attr, i, f"{label} must not exceed {maximum:,.0f}.")]
    return []


def check_nra(code, c, i, attr="nra", required=True, giptip=False):
    """RESOLVED 2026-09-08 (tender_tool_category_master.xlsx OpenItems #1 / #1b / #15).
    List-membership validation against the live TT's real NRA dropdown, not a typed numeric
    range. 'Custom'/'Custom NRA' is a valid selection in its own right — it means NRA is
    sourced elsewhere (see module docstring), so no further numeric check applies here when
    it's selected. Pass giptip=True for GIP/TIP, which use a different NRA option list."""
    v = getattr(c, attr, None)
    if v is None or (isinstance(v, str) and not v.strip()):
        return [Issue(code, attr, i, "NRA is required.")] if required else []
    if CMD.nra_is_custom(v):
        return []   # valid selection; effective value is sourced elsewhere — see docstring
    if not CMD.is_valid_nra(v, giptip=giptip):
        choices = ", ".join(CMD.nra_choices(giptip=giptip))
        return [Issue(code, attr, i, f"NRA must be one of: {choices}.")]
    return []


def check_deferred(code, c, i, flag="deferred_retirals", age="deferred_retirement_age", nra_attr="nra"):
    if not getattr(c, flag, False):
        return []
    v = getattr(c, age, None)
    nra = getattr(c, nra_attr, None)
    if v is None:
        return [Issue(code, age, i, "Required when deferred retirals is Yes.")]
    # a Custom/'Custom NRA' category-level NRA has no numeric value to compare against
    if nra is not None and not CMD.nra_is_custom(nra) and isinstance(nra, (int, float)) and v < nra:
        return [Issue(code, age, i, "Must be >= NRA.")]
    if v > 99:                                     # deferred retirement age tops out at 99
        return [Issue(code, age, i, "Must be <= 99.")]
    return []


def check_ctc(code, c, i, flag="include_cover_to_continue", defn="ctc_definition"):
    if getattr(c, flag, False) and not (getattr(c, defn, "") or "").strip():
        return [Issue(code, defn, i, "CTC definition is required when cover to continue is Yes.")]
    return []


# ---------------------------------------------------------------------------
# Generic parquet-driven dropdown validator — added 2026-09-10 (GLA rows 32-50 pass).
# Every FieldSpec's `choices` list is now sourced from category_master_data.options()
# (the tender_tool_category_master.xlsx -> parquet pipeline) instead of being duplicated
# as a hardcoded rules/validation_lists.py constant, so this one function replaces the
# need for a bespoke check_* per dropdown field, for ANY product built on FieldSpec/base.py
# - not just GLA. Only checks kind='text' fields: 'num'-kind fields with choices (e.g. NRA's
# 55-65-plus-'Custom' list) keep their own dedicated checks (check_nra/check_deferred),
# since those involve cross-field/sentinel logic a flat list-membership check can't express.
# ---------------------------------------------------------------------------
def check_choice_fields(code, field_specs, c, i):
    """Validate every kind='text' FieldSpec with a fixed `choices` list against the
    category's current value. Skips a field entirely while it's disabled/greyed (its
    `enabled_when` dependency isn't met) - mirrors the grid's own 'locked, so don't flag'
    visual behaviour, and avoids false positives on a still-default category that simply
    hasn't touched that dependent field yet (e.g. GLA's conversion_option_structure /
    ctc_definition, both gated on include_conversion_option)."""
    out = []
    for spec in field_specs:
        if spec.kind != "text" or spec.choices is None:
            continue
        if spec.enabled_when is not None and not spec.is_enabled(c):
            continue
        v = getattr(c, spec.key, None)
        if v not in spec.choices:
            out.append(Issue(code, spec.key, i, f"Must be one of: {', '.join(spec.choices)}."))
    return out


def variant_from(tile, default="standalone"):
    """Infer this tile's variant/frontend from every available tile-level signal, in
    priority order. 2026-09-08 CONSOLIDATION (OpenItems #7 + #17): single source of truth,
    replacing three separately-maintained copies (this function, dataio.importer's local
    _variant_from_tile(), and products.education's local _variant_from()). Confirmed via
    full call-graph trace that all three were either fully masked (CI/LSDB's copy was always
    overwritten post-construction by importer.py using its own top-level reading) or already
    agreeing in every real case — so this consolidation changes no final observed behaviour,
    it only removes the duplication and closes the transient window where a freshly
    constructed CICategory/LSDBCategory object briefly held a wrong variant before being
    overwritten.

    Checks, in order: lsdb_type, ci_type, variant (top-level tile keys - the confirmed JSON
    contract shape, siblings of 'product', not nested in fields), then fields.basis (older/
    partial tiles), then the tile's own 'product' name (covers Education tiles like
    'Education Guardian' which carry no dedicated variant key of their own - only a
    recognised bucket match is trusted from 'product', to avoid a plain product code like
    'CI' or 'GLA' being misread as a variant guess).

    Returns the first recognised label (accelerator/standalone/guardian/eac); if a checked
    top-level key is present but unrecognised, returns it lowercased/stripped as-is (forward-
    compat passthrough, matching the original importer behaviour); returns `default` only if
    nothing at all was found or recognised.
    """
    def classify(raw):
        s = str(raw).strip().lower()
        if "acc" in s:
            return "accelerator"
        if "guardian" in s:
            return "guardian"
        if "educate" in s or "child" in s:
            return "eac"
        if "stand" in s or s == "sa":
            return "standalone"
        return s   # unrecognised but present -> raw passthrough (forward-compat)

    for key in ("lsdb_type", "ci_type", "variant"):
        v = tile.get(key)
        if v:
            return classify(v)

    basis = (tile.get("fields", {}) or {}).get("basis")
    if basis:
        return classify(basis)

    product = tile.get("product")
    if product:
        c = classify(product)
        if c in ("accelerator", "standalone", "guardian", "eac"):
            return c

    return default


def _check_num_nonneg(code, i, label, value):
    """A shared, minimal sanity check for the GIP/TIP benefit-editor's numeric fields
    (layer %, thresholds, plus-additional, overall maximum, waivers, HCC amounts). TT-
    confirmed (2026-09-09, OpenItems #5) via xlwings: NONE of these cells carry an Excel
    Data Validation numeric range in the live TT (checked every field, both category
    blocks) — so no TT-sourced upper bound exists to enforce here, matching this module's
    own prior note that 'no cap was found in the TT'. Negative values have no business
    meaning for any of them, so that alone is checked; nothing further is invented."""
    if value is not None and value < 0:
        return [Issue(code, label, i, "Must not be negative.")]
    return []


def check_benefit_details(code, detail, i):
    """Validate one category's rich GIP/TIP benefit_details object (benefits.benefit_details
    .GIPTIPBenefit — the Initial/Extended Period definitions, Waivers and HCC Waiver block).
    2026-09-09 (OpenItems #5). Every rule below was confirmed via direct xlwings inspection
    of the live Combined Tech Tool's 'GIP - Benefits' / 'TIP - Benefits' sheets, cross-checked
    across both existing category blocks to rule out a stale/one-off workbook artifact
    before treating anything as a genuine, consistent rule.

    Silently returns [] for any object that isn't a GIPTIPBenefit (e.g. Extended Family
    Cover's ExtFCBenefit, which has a structurally different shape and needs its own,
    separate age-band validator — not built in this pass) — callers do not need to type-
    check before calling this.

    Confirmed, TT-verified GIP vs TIP difference on Extended Period disability type ONLY:
    GIP constrains it via a real dropdown Data Validation (checked both category blocks);
    TIP has no Data Validation on this one field. That split is applied below.

    HCC Waiver block (Include/Payment Period/Payment Type/Escalation Type): the live TT's
    Data Validation was found configured for GIP but missing for TIP (2026-09-09 xlwings
    check, both category blocks). Business-confirmed (2026-09-09, the user): HCC Waiver IS
    a real, intended feature for TIP too - the missing TT Data Validation was a workbook
    configuration gap, not a deliberate product difference. So HCC validation is applied to
    BOTH products here, unlike the Extended Period disability-type split above."""
    if not isinstance(detail, BD.GIPTIPBenefit):
        return []
    out = []
    disability_types = CMD.options("DISABILITY_TYPES")
    extended_disability_types = CMD.options("EXTENDED_DISABILITY_TYPES")
    initial_periods = CMD.options("INITIAL_PERIODS")
    yes_no = CMD.options("YES_NO")
    waiver_pct_specified = CMD.options("WAIVER_PCT_SPECIFIED")
    payment_periods = [int(value) for value in CMD.options("HCC_PAYMENT_PERIODS")]
    payment_types = CMD.options("PAYMENT_TYPES")
    escalation_types = CMD.options("ESCALATION_TYPES_HCC")

    # -- Initial Period: disability type, period length and waiver-included are all
    #    TT-validated dropdowns for BOTH GIP and TIP. --
    init = detail.initial
    if init.disability_type not in disability_types:
        out.append(Issue(code, "initial.disability_type", i,
                         f"Must be one of: {', '.join(disability_types)}."))
    if init.initial_period not in initial_periods:
        out.append(Issue(code, "initial.initial_period", i,
                         f"Must be one of: {', '.join(initial_periods)}."))
    if init.waiver_included not in yes_no:
        out.append(Issue(code, "initial.waiver_included", i, "Must be Yes or No."))

    # -- Extended Period: disability type is GIP-only per the TT (see docstring); the
    #    Initial-vs-Extended distinction (EXTENDED_DISABILITY_TYPES vs DISABILITY_TYPES)
    #    is itself a real, confirmed TT rule, not a simplification. --
    ext = detail.extended
    if code == "GIP":
        if ext.disability_type not in extended_disability_types:
            out.append(Issue(code, "extended.disability_type", i,
                             f"Must be one of: {', '.join(extended_disability_types)} "
                             f"(GIP's Extended Period list)."))
    # TIP: deliberately not validated — TT confirms no Data Validation exists here.

    # -- Numeric layer/threshold/plus-additional/overall-maximum fields, both periods,
    #    both products: no TT cap exists (see _check_num_nonneg), just non-negativity. --
    for label, period in (("initial", init), ("extended", ext)):
        for idx, layer in enumerate(period.layers, start=1):
            out += _check_num_nonneg(code, i, f"{label}.layers[{idx}].pct", layer.pct)
            out += _check_num_nonneg(code, i, f"{label}.layers[{idx}].threshold", layer.threshold)
        out += _check_num_nonneg(code, i, f"{label}.plus_additional_pct", period.plus_additional_pct)
        out += _check_num_nonneg(code, i, f"{label}.plus_additional_threshold",
                                 period.plus_additional_threshold)
        out += _check_num_nonneg(code, i, f"{label}.overall_maximum", period.overall_maximum)

    # -- Waivers block: TT-validated dropdown + non-negative amounts, both products. --
    if detail.waiver_pct_specified not in waiver_pct_specified:
        out.append(Issue(code, "waiver_pct_specified", i,
                         f"Must be one of: {', '.join(waiver_pct_specified)}."))
    out += _check_num_nonneg(code, i, "employer_waiver", detail.employer_waiver)
    out += _check_num_nonneg(code, i, "employee_waiver", detail.employee_waiver)

    # -- HCC Waiver block: business-confirmed 2026-09-09 to apply to BOTH GIP and TIP (the
    #    TT's missing Data Validation on TIP's HCC cells was a workbook config gap, not a
    #    real product difference - see docstring). Numeric fields get the same
    #    non-negativity check for both products regardless. --
    hcc = detail.hcc
    if hcc.include not in yes_no:
        out.append(Issue(code, "hcc.include", i, "Must be Yes or No."))
    if hcc.payment_period_months not in payment_periods:
        out.append(Issue(code, "hcc.payment_period_months", i,
                         f"Must be one of: {', '.join(str(x) for x in payment_periods)}."))
    if hcc.payment_type not in payment_types:
        out.append(Issue(code, "hcc.payment_type", i,
                         f"Must be one of: {', '.join(payment_types)}."))
    if hcc.escalation_type not in escalation_types:
        out.append(Issue(code, "hcc.escalation_type", i,
                         f"Must be one of: {', '.join(escalation_types)}."))
    out += _check_num_nonneg(code, i, "hcc.nominal_amount", hcc.nominal_amount)
    out += _check_num_nonneg(code, i, "hcc.escalation_pct", hcc.escalation_pct)

    return out


# ---------------------------------------------------------------------------
# Premium Refund Option (PRO) validation — added 2026-09-10, completing OpenItems #11.
# TT-confirmed (Category Inputs rows 22-29): every PRO field except pro_loading is a
# DISCRETE dropdown list, not the continuous 0-50 / 0-100% ranges the UI previously
# exposed. pro_loading has NO Data Validation anywhere in the live TT — only a
# non-negativity check is applied, matching the minimal-bound approach already used for
# GIP/TIP's uncapped numeric fields in check_benefit_details().
# ---------------------------------------------------------------------------
def check_pro(pr) -> list:
    """Validates a benefits.premium_refund.PremiumRefund instance. Callers should gate on
    pr.enabled before calling this so a quote that never switched PRO on isn't flagged for
    its still-default field values. code/index on every Issue are fixed as ("PRO", -1)
    since this is a single per-quote block, not a per-category one."""
    out = []

    period_choices = {int(x) for x in CMD.pro_options("period")}
    if pr.period not in period_choices:
        out.append(Issue("PRO", "period", -1,
                         f"Must be one of: {', '.join(str(x) for x in sorted(period_choices))}."))

    if pr.premium_definition not in CMD.pro_options("premium_definition"):
        out.append(Issue("PRO", "premium_definition", -1,
                         f"Must be one of: {', '.join(CMD.pro_options('premium_definition'))}."))

    share_raw = CMD.pro_options("share_pct")
    share_choices = {round(float(x) / 100.0, 6) for x in share_raw}
    if pr.share_pct is None or round(float(pr.share_pct), 6) not in share_choices:
        out.append(Issue("PRO", "share_pct", -1, f"Must be one of: {', '.join(share_raw)}%."))

    pct_raw = CMD.pro_options("pct_of_premium")
    pct_choices = {round(float(x) / 100.0, 6) for x in pct_raw}
    if pr.pct_of_premium is None or round(float(pr.pct_of_premium), 6) not in pct_choices:
        out.append(Issue("PRO", "pct_of_premium", -1, f"Must be one of: {', '.join(pct_raw)}%."))

    if pr.losses_carried_forward not in CMD.options("YES_NO"):
        out.append(Issue("PRO", "losses_carried_forward", -1, "Must be Yes or No."))

    if pr.pro_loading is not None and pr.pro_loading < 0:
        out.append(Issue("PRO", "pro_loading", -1, "PRO Loading cannot be negative."))

    return out


def check_num_choice(code, c, i, attr, label, choices, cover_type_attr=None, required_when_active=True):
    """Generic choices-membership check for a numeric field whose valid values come
    from a fixed list (e.g. Education's Benefit Multiple: 0.5/1/1.5/2), tolerant of
    the source list being stored as strings (mirrors PRO's _pct_combo tolerance).
    """
    v = getattr(c, attr, None)
    if cover_type_attr is not None and getattr(c, cover_type_attr, None) != "Multiple":
        # 2026-10-06 FIX: locked (enabled_when = cover_type_uses_multiple) -> not validated; the old warning was unactionable.
        return []
    if v is None:
        return [Issue(code, attr, i, f"{label} is required.")] if required_when_active else []
    try:
        choice_floats = {round(float(x), 6) for x in choices}
        ok = round(float(v), 6) in choice_floats
    except (TypeError, ValueError):
        ok = False
    if not ok:
        opts = ", ".join(str(x) for x in choices)
        return [Issue(code, attr, i, f"{label} must be one of: {opts}.")]
    return []


# --- Relocated from rules/validation_lists.py (parquet-migration cleanup, 2026-09-25) ---
# cover_type_uses_multiple was the one FUNCTION still living in validation_lists.py (everything
# else there was a plain data constant). Functions can't live in a parquet file, so this moves
# here permanently rather than getting a parquet equivalent. Logic is unchanged, verbatim.
COVER_TYPES_WITH_MULTIPLE = {"Multiple"}


def cover_type_uses_multiple(c, attr="cover_type"):
    return getattr(c, attr, None) in COVER_TYPES_WITH_MULTIPLE


# ci.py's one dependency on validation_lists.py besides the function above. Confirmed via
# audit (2026-09-25) to have no KeyedTables/parquet equivalent yet; small enough (1 product,
# 1 literal) to relocate here rather than add new workbook infrastructure for it.
CI_NO_CONVERSION_OPTION = {"Cancer_Protect"}


def _orb_in_options(value, valid):
    """2026-10-06 FIX: ORB option lists are stored as TEXT ('500000', '0.3', '5') while
    _pull_orb() parses numeric dropdowns to float/int, so a plain `value in valid`
    flagged every numeric pick as invalid. Match exact first, then by string, then
    numerically (tolerant of float drift such as 0.30000000000000004). Shared by all ORB
    products (GLA / LSDB / CI)."""
    import math
    if value is None:
        return False
    if isinstance(value, str) and not value.strip():
        return False
    if value in valid or str(value).strip() in valid:
        return True
    try:
        fv = float(value)
    except (TypeError, ValueError):
        return False
    for o in valid:
        try:
            if math.isclose(float(o), fv, rel_tol=1e-9, abs_tol=1e-9):
                return True
        except (TypeError, ValueError):
            continue
    return False


def _orb_options_msg(valid):
    return (f"Must be one of: {', '.join(valid)}." if len(valid) <= 12
            else "Select a value from the list.")


def check_orb_fields(code, detail, i, category=None):
    """Validate one category's rich ORB (OrbProductDetail) fields. Driven entirely by
    orb_master_data.FIELD_INFO (parquet-backed) -- never hardcodes which fields are
    dropdown/conditional_dropdown/numeric_free.

    Silently returns [] for:
      - any object that isn't an OrbProductDetail (same type-guard convention as
        check_benefit_details()).
      - a category whose underlying product's include_orb == 'No'/unset -- an unused ORB
        block's still-default fields shouldn't be flagged (mirrors check_choice_fields'
        enabled_when skip).

    numeric_free fields (age_bands, flex_categories, max_level_change, max_voluntary_flex)
    are NOT validated -- confirmed OPEN ITEM, no min/max/required rule found in the live TT
    (orb_master.xlsx OpenItems ref #3). Revisit if business confirms a rule.
    """
    if not isinstance(detail, OrbDetails.OrbProductDetail):
        return []
    include_orb = getattr(category, "include_orb", None) if category is not None else None
    if include_orb is None or str(include_orb).strip().lower() in ("", "no"):
        return []

    out = []
    for field_key, info in orb_master_data.FIELD_INFO.items():
        if not hasattr(detail, field_key):
            continue
        # mirrors _apply_orb_gating's visibility gates -- don't flag a field the user
        # can't currently see/edit
        if field_key in ("specified_date_day", "specified_date_month"):
            if getattr(detail, "age_definition", None) != "Specified Date":
                continue
        if field_key in ("flexible_increments_allowed", "total_insured_eoh_display_based_on",
                         "core_cover_applicable_2", "separate_core_orb_combination_2"):
            if getattr(detail, "benefit_structure", None) != "Optional Insurance with Flex Options":
                continue

        value = getattr(detail, field_key)
        kind = info["kind"]

        if kind == "dropdown":
            valid = orb_master_data.options(field_key)
            if not _orb_in_options(value, valid):
                out.append(Issue(code, field_key, i, _orb_options_msg(valid)))

        elif kind == "conditional_dropdown":
            rom = getattr(detail, "rand_or_multiple", None)
            if rom not in ("Rand Amount", "Multiple"):
                continue  # rand_or_multiple's own dropdown check already flags this
            try:
                valid = orb_master_data.conditional_options(field_key, rom)
            except RuntimeError:
                continue  # confirmed OPEN ITEM (empty option group) -- can't validate yet
            if not _orb_in_options(value, valid):
                out.append(Issue(code, field_key, i, _orb_options_msg(valid)))
        # kind == "numeric_free": deliberately not validated, see docstring.

    return out
