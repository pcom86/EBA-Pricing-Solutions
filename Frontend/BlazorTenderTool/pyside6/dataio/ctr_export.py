"""CTR export — builds the .ctr workbook itself, matching the tool's real sheets.

The "CatInput" and "Scheme Details" sheets are produced in the EXACT layout of the tool's
"CatInput-Save" and "Scheme Details - Save" sheets (headers extracted verbatim into
ctr_catinput_layout.py). In CatInput, categories are ROWS (col A = 1..N from row 4; the ORB
block from row 27) and products/fields are COLUMNS: columns B..Q are a Yes/No product
presence matrix, and from column R each product/variant has a detail block (product on row
2, field label on row 3) starting with Category Name + Category Flag. Scheme Details is a
horizontal sheet (row 2 headers, row 3 values). Member Data sheets use the CopyDataToSheets
column remap. Pure — no Qt."""
import re
from datetime import date

import products
import benefits.benefit_details as BD
import benefits.premium_refund as premium_refund
import dataio.ctr_catinput_layout as L
from core.constants import MAX_CATEGORIES, FIRST_CATEGORY_CODE
from rules.member_data import fc_covered_population_stats

# ---- CatInput: product name (row 3 / row 2) -> app product code ----
PRESENCE_TO_CODE = {
    "GLA": "GLA", "LSDB": "LSDB", "CI": "CI", "Spouse - GLA": "Spouse - GLA",
    "Spouse - LSDB": "Spouse - LSDB", "FC": "FC", "GIP": "GIP", "TIP": "TIP",
    "Terminal Illness Cover": "Terminal Illness Cover", "Accidental Death": "Accidental Death",
    "Accidental Disability": "Accidental Disability", "Dismemberment": "Dismemberment",
    "S&C Income Cover": "Spouses & Children's Income Cover", "Educate a Child": "Education",
    "Extended Family Cover": "Extended Family Cover",
    # no app product:
    "DC Risk": None,
}
# row-2 detail-block group header -> (app product code, variant or None)
GROUP_TO_PRODUCT = {
    "Group Life Assurance": ("GLA", None),
    "LSDB - Accelerator": ("LSDB", "accelerator"),
    "Critical Incidents - Accelerator": ("CI", "accelerator"),
    "Spouses - GLA": ("Spouse - GLA", None),
    "Spouses - LSDB": ("Spouse - LSDB", None),
    "Standalone LSDB": ("LSDB", "standalone"),
    "Standalone CI": ("CI", "standalone"),
    "Terminal Illness Cover": ("Terminal Illness Cover", None),
    "Accidental Death": ("Accidental Death", None),
    "Accidental Disability": ("Accidental Disability", None),
    "Dismemberment": ("Dismemberment", None),
    "S & C Income Cover": ("Spouses & Children's Income Cover", None),
    "Educate a Child": ("Education", None),
    "FC": ("FC", None),
    "GIP": ("GIP", None),
    "TIP": ("TIP", None),
    "Ext FC": ("Extended Family Cover", None),
}
_LABEL_OVERRIDE = {
    "Child(Age 14+)": "child_14_plus", "Child(Age 6-13)": "child_6_13", "Child(Age 2-5)": "child_2_5",
    "Child(Under Age 2)": "child_under_2", "Child(Stillborn)": "child_stillborn",
    "Escalation %": "escalation_pct", "Pre-Ex (Before)": "pre_ex_before", "Pre-Ex (After)": "pre_ex_after",
    "Death & LSDB Paid Up Benefits": "death_and_lsdb_paid_up_benefits", "Maximum No of Spouses": "maximum_no_of_spouses",
    "Initial Period": "initial_period_months", "Parents In-Law": "parents_in_law",
    "Maximum Cover Amount": "maximum_cover_amount", "Maximum Cover": "maximum_cover",
    "Definition of Disability": "definition_of_disability", "Disability Definition": "disability_definition",
}
_SKIP_LABELS = {"Category", "Category Name", "Category Flag"}


def _attr_for(label):
    if label in _LABEL_OVERRIDE:
        return _LABEL_OVERRIDE[label]
    return re.sub(r"[^0-9a-z]+", "_", label.lower()).strip("_")


def _cell(m, key):
    v = getattr(m, key, None)
    return "" if v is None else v


def _write_input_cell(ws, row, column, value):
    """Write input values literally; intentional formulas must use a separate write."""
    cell = ws.cell(row=row, column=column, value=value)
    if isinstance(value, str) and cell.data_type == "f":
        cell.data_type = "s"


def _block_map():
    """col -> (code, variant) for detail columns, from the row-2 group headers."""
    out = {}
    cur = None
    for c in range(1, L.MAIN_MAXCOL + 1):
        h = L.ROW2.get(c)
        if h in GROUP_TO_PRODUCT:
            cur = GROUP_TO_PRODUCT[h]
        if c >= 18 and cur is not None:
            out[c] = cur
    return out


def _default_benefit(code, variant, _cache):
    """A fresh, fully-defaulted benefit object for (product, variant), built once and
    reused. These are the SAME defaults a newly-allocated cell gets on the product page
    (Product.new_for -> the product's dataclass defaults), so the two never drift."""
    key = (code, variant)
    if key not in _cache:
        prod = products.get(code)
        _cache[key] = prod.new_for(variant) if prod is not None else None
    return _cache[key]


# How booleans are written into the CTR detail blocks. The product presence matrix (columns
# B..Q) uses the strings "Yes"/"No", so the detail-block booleans match that convention by
# default instead of writing Excel TRUE/FALSE. CONFIRM against a real .ctr — if the tool
# actually stores Excel booleans there, set BOOL_YES_NO = False in this one place.
BOOL_YES_NO = True


def _bool_cell(v):
    if BOOL_YES_NO:
        return "Yes" if v else "No"
    return bool(v)


def _field_value(prod, obj, attr):
    """The value to write for one detail-block field, never leaving a numeric, boolean or
    dropdown cell blank: numbers default to 0, booleans to Yes/No (see BOOL_YES_NO), choice
    fields to their first option. Free-text with no value is written as an empty string (a set
    cell rather than a truly empty one). CONFIRM: exact template defaults for the free-text /
    dropdown fields should be checked against a real .ctr."""
    spec = None
    if prod is not None:
        spec = next((f for f in prod.fields if f.key == attr), None)
    v = getattr(obj, attr, None)
    if spec is not None:
        if spec.kind == "num":
            return 0 if v is None else v
        if spec.kind == "bool":
            return _bool_cell(v)
        if v not in (None, ""):
            return v
        return spec.choices[0] if spec.choices else ""
    if isinstance(v, bool):
        return _bool_cell(v)
    if isinstance(v, (int, float)):
        return v
    return "" if v is None else v


# --- default for CTR columns the app does not model, inferred from the column label so the
# cell type is plausible and never blank. CONFIRM against a real .ctr: this is a heuristic
# to avoid empty cells; the proper fix is to model every column on each product. ---
_TEXT_LABELS = {
    "cover type", "product option", "conversion option structure", "definition of disability",
    "disability definition", "ctc definition", "reduction period", "reinstatement period",
    "tax options", "escalation type", "waiting period", "backdating", "pre-ex (before)",
    "pre-ex (after)", "initial period", "payment period", "payment type", "family unit",
    "benefit structure main", "benefit structure age bands", "table ages",
    "benefit structure categories", "table categories", "express over gla option",
    "category split options", "table detail parents", "table detail family", "conversion option",
}
_BOOL_LABELS = {
    "deferred retirals", "cover net of tax", "pensioner category", "paid up benefits",
    "death paid up benefits", "lsdb paid up benefits", "death & lsdb paid up benefits",
    "reinstatement of gla cover", "spread initial year cost", "initial year cost spread already",
    "waiver included?", "employer waiver", "employee waiver", "parents", "parents in-law",
    "extended family", "extended parent dist available", "extended family dist available",
    "cover to continue", "waiver", "deferred retirement age known",
}
_NUM_HINTS = ("%", "amount", "cover", "multiple", "nra", "age", "period", "number",
              "no of", "layer", "perc", "salary", "proportion", "maximum", "nominal", "spouses")

# Non-empty defaults for descriptive / dropdown columns. openpyxl collapses "" back to an
# empty cell on reload, so a text default MUST be a real string. These are business-reasonable
# PLACEHOLDERS chosen so no cell is blank — CONFIRM every one against a real .ctr, since the
# tool's dropdowns likely expect specific option text.
_TEXT_DEFAULTS = {
    "cover type": "Multiple", "escalation type": "None", "disability definition": "Own Occupation",
    "definition of disability": "Own Occupation", "ctc definition": "Total Package",
    "payment period": "Monthly", "payment type": "Monthly", "reduction period": "None",
    "product option": "Standard", "reinstatement period": "None", "tax options": "Taxable",
    "waiting period": "None", "backdating": "No", "pre-ex (before)": "None", "pre-ex (after)": "None",
    "initial period": "None", "conversion option structure": "Standard", "conversion option": "No",
    "table detail parents": "Standard", "table detail family": "Standard", "family unit": "Standard",
    "benefit structure main": "Standard", "benefit structure age bands": "Standard",
    "table ages": "Standard", "benefit structure categories": "Standard", "table categories": "Standard",
    "express over gla option": "No", "category split options": "Standard",
}


def _label_default(label):
    l = (label or "").strip().lower()
    if not l:
        return ""
    if l in _TEXT_DEFAULTS:
        return _TEXT_DEFAULTS[l]
    if l in _TEXT_LABELS:
        return ""
    if l.startswith("include ") or l.startswith("allow ") or l in _BOOL_LABELS:
        return _bool_cell(False)
    if any(h in l for h in _NUM_HINTS):
        return 0
    return ""


# ---- GIP / TIP / Extended-FC benefit-block columns come from the rich editor
# (quote.benefit_details), NOT the flat product. Each maps a CatInput-Save column to a path
# into the detail object. Verified against Combined_Tech_Tool's CatInput-Save formulas
# (INDIRECT("GIP_Benefits_Cat_"&n) / "..._Ext_Cat_"&n / ExtFam named ranges / ARRAYTOTEXT).
# Path grammar is documented on _bd_get. ----
_GIP_BD = {
    167: "initial.disability_type", 168: "initial.initial_period",
    169: "initial.layers[0].pct", 170: "initial.layers[0].threshold",
    171: "initial.layers[1].pct", 172: "initial.layers[1].threshold",
    173: "initial.layers[2].pct", 174: "initial.layers[2].threshold",
    175: "initial.layers[3].pct", 176: "initial.layers[3].threshold",
    177: "initial.plus_additional_pct", 178: "initial.plus_additional_threshold",
    179: "initial.overall_maximum", 180: "employer_waiver", 181: "employee_waiver",
    182: "extended.disability_type",
    183: "extended.layers[0].pct", 184: "extended.layers[0].threshold",
    185: "extended.layers[1].pct", 186: "extended.layers[1].threshold",
    187: "extended.layers[2].pct", 188: "extended.layers[2].threshold",
    189: "extended.layers[3].pct", 190: "extended.layers[3].threshold",
    191: "extended.overall_maximum",
    192: "hcc.include", 193: "hcc.payment_period_months", 194: "hcc.payment_type",
    195: "hcc.nominal_amount", 196: "hcc.escalation_type", 197: "hcc.escalation_pct",
    240: "waiver_pct_specified",
}
_TIP_BD = {
    209: "initial.disability_type", 210: "initial.initial_period",
    211: "initial.layers[0].pct", 212: "initial.layers[0].threshold",
    213: "initial.layers[1].pct", 214: "initial.layers[1].threshold",
    215: "initial.layers[2].pct", 216: "initial.layers[2].threshold",
    217: "initial.layers[3].pct", 218: "initial.layers[3].threshold",
    219: "initial.plus_additional_pct", 220: "initial.plus_additional_threshold",
    221: "initial.overall_maximum", 222: "employer_waiver", 223: "employee_waiver",
    224: "extended.disability_type",
    225: "extended.layers[0].pct", 226: "extended.layers[0].threshold",
    227: "extended.layers[1].pct", 228: "extended.layers[1].threshold",
    229: "extended.layers[2].pct", 230: "extended.layers[2].threshold",
    231: "extended.layers[3].pct", 232: "extended.layers[3].threshold",
    233: "extended.overall_maximum",
    234: "hcc.include", 235: "hcc.payment_period_months", 236: "hcc.payment_type",
    237: "hcc.nominal_amount", 238: "hcc.escalation_type", 239: "hcc.escalation_pct",
    242: "waiver_pct_specified",
}
_EXTFC_BD = {
    245: "ext_other_fam_selected", 246: "ext_parents_selected",
    247: "proportion_males", 248: "average_annual_salary",
    249: "extended_parent_dist_available", 250: "extended_family_dist_available",
    251: "@parent_bands", 252: "@family_bands",   # @name = ARRAYTOTEXT band encoding
}
_BD_MAPS = {"GIP": _GIP_BD, "TIP": _TIP_BD, "Extended Family Cover": _EXTFC_BD}


def _num_text(x):
    """Number as Excel-style text for the band encoding: 10000.0 -> '10000'."""
    if x is None:
        return ""
    try:
        f = float(x)
    except (TypeError, ValueError):
        return str(x)
    return str(int(f)) if f.is_integer() else str(f)


def _bands_to_text(bands):
    """Encode an age-band table the way the workbook's 'Table Detail' cell does: each band as
    'start, end, cover' (ARRAYTOTEXT of the row), bands joined by '; '. The tool pads to a
    fixed 10 rows with empty segments; we emit only the populated bands. CONFIRM padding if a
    downstream reader depends on exactly 10 segments."""
    return "; ".join(", ".join(_num_text(v) for v in (b.start_age, b.end_age, b.cover))
                     for b in (bands or []))


def _bd_get(detail, path):
    """Resolve a benefit_details path. Grammar:
      '@parent_bands' / '@family_bands'      -> ARRAYTOTEXT band encoding
      'initial.<attr>' / 'extended.<attr>'   -> that period's scalar (disability_type, ...)
      'initial.layers[i].pct|threshold'      -> a benefit layer cell
      'hcc.<attr>'                           -> the HCC waiver block
      '<attr>'                               -> a top-level field (employer_waiver, ext_*...)"""
    if path.startswith("@"):
        return _bands_to_text(getattr(detail, path[1:], None))
    if "." not in path:
        return getattr(detail, path, None)
    head, rest = path.split(".", 1)
    seg = getattr(detail, head, None)
    if seg is None:
        return None
    m = re.match(r"layers\[(\d+)\]\.(pct|threshold)$", rest)
    if m:
        layers = getattr(seg, "layers", []) or []
        i = int(m.group(1))
        return getattr(layers[i], m.group(2), None) if i < len(layers) else None
    return getattr(seg, rest, None)


def _bd_value(detail, path):
    """Value to write for a benefit_details column: text / Yes-No pass through (the models
    already store 'Yes'/'No' strings); a missing number becomes 0 (never a blank cell)."""
    v = _bd_get(detail, path)
    if v is None:
        return "" if path.startswith("@") else 0
    return v


def _fc_family_unit(quote):
    """CatInput-Save col 148 is a single 'Family Unit' cell. The app keeps family unit per
    FC category (FCCategory.family_unit), so mirror the first allocated FC category's value;
    fall back to the template default when FC isn't allocated / left unset. CONFIRM if the
    business ever needs different family units per FC category represented here (this cell
    can hold only one)."""
    cells = quote.benefits.get("FC", {})
    for cat in sorted(quote.allocation.get("FC", set())):
        obj = cells.get(cat)
        fu = (getattr(obj, "family_unit", "") or "").strip() if obj is not None else ""
        if fu:
            return fu
    return "Member, Spouse & Child"


def _sheet_has_data(quote, sheet):
    """True if a member-data sheet holds at least one non-blank row."""
    return any(not m.is_blank() for m in quote.members.get(sheet, []))


def _write_catinput_row1_values(ws, state, quote):
    """Row 1 'General Category Details' values that are NOT part of a category block. In the
    workbook these are formulas into the active Quote sheet; here they are computed from the
    exported quote. Columns verified from CatInput-Save row-1 formulas:
      8   Number of Categories          <- scheme category count (shared spine, so per quote)
      12  Individual member data sheets <- Yes if any per-product member sheet has data
      20  Premium Refund Option on/off  <- quote.premium_refund.enabled
      21  PRO Loading                   <- quote.premium_refund.pro_loading
      22-27 PRO applicable to GLA/LSDB/CI/GIP/FC/TIP <- quote.premium_refund.applies[...]
      62  Use SP member data?           <- Yes if the SP member sheet has data
      148 Family Unit                   <- first allocated FC category's family_unit"""
    from rules.member_data import PRODUCT_SHEETS
    pr = quote.premium_refund

    ws.cell(row=1, column=8, value=len(state.categories.items))   # active category count
    individual = any(_sheet_has_data(quote, s) for s in PRODUCT_SHEETS)   # GLA/FC/GIP/TIP/SP
    ws.cell(row=1, column=12, value="Yes" if individual else "No")

    ws.cell(row=1, column=20, value="Yes" if pr.enabled else "No")
    ws.cell(row=1, column=21, value=0 if pr.pro_loading is None else pr.pro_loading)
    for offset, code in enumerate(premium_refund.PRO_PRODUCTS):   # 22..27, in F43:F48 order
        ws.cell(row=1, column=22 + offset, value="Yes" if pr.applies_to(code) else "No")

    ws.cell(row=1, column=62, value="Yes" if _sheet_has_data(quote, "Member Data - SP") else "No")
    _write_input_cell(ws, 1, 148, _fc_family_unit(quote))


# 2026-10-08: a field locked by its FieldSpec.enabled_when is NOT exported -- the cell is left
# empty so a stale value (e.g. a Benefit Multiple left at 4.0 after Cover Type moved away from
# "Multiple") can never reach the CTR. Scoped to benefit_multiple; other lockable fields are
# deliberately untouched.
def _is_locked_multiple(prod, variant, obj, attr):
    if attr != "benefit_multiple" or prod is None or obj is None:
        return False
    spec = next((f for f in prod.fields_for(variant) if f.key == attr), None)
    return spec is not None and not spec.is_enabled(obj)


_NO_WRITE = object()          # sentinel: leave the cell untouched (distinct from writing None)
_FC_PARENT_COLS = (140, 141)  # FC 'Parents' / 'Parents In-Law': blank in the tool (no formula)


class _CatInputContext:
    """Per-export state shared by every CatInput category row."""

    def __init__(self, quote, extfc_overrides):
        self.quote = quote
        self.extfc_overrides = extfc_overrides
        self.blocks = _block_map()
        self.default_cache = {}
        self.detail_cache = {}

    def detail_for(self, code, cat_code, active):
        """The quote's rich benefit detail for an active cell, else one shared default per product."""
        obj = self.quote.benefit_details.get(code, {}).get(cat_code) if active else None
        if obj is not None:
            return obj
        if code not in self.detail_cache:
            self.detail_cache[code] = BD.new_detail(code)
        return self.detail_cache[code]


def _write_catinput(ws, state, quote):
    """Write the CatInput-Save sheet: headers, row-1 scheme values, the fixed 20-row category
    spine (presence matrix + every product block) and the ORB block.

    2026-09-29 (Extended Family Cover audit): TT-confirmed 'proportion_males' /
    'average_annual_salary' on the Ext-FC rich editor are scheme-wide, always-computed, never
    user-editable figures (no DV, no VBA write-back on the live 'Extended Family - Benefits'
    sheet) - see rules/member_data.fc_covered_population_stats(). They are computed once here
    and override whatever stale value the UI/import stored on the model.

    2026-11-02 audit S6c: split into one helper per section; output is cell-for-cell identical."""
    pct_male, avg_salary = fc_covered_population_stats(quote)
    _write_catinput_headers(ws)
    _write_catinput_row1_values(ws, state, quote)   # H1 count + member-sheet flags + PRO + family unit
    ctx = _CatInputContext(quote, {"proportion_males": pct_male, "average_annual_salary": avg_salary})
    cats = state.categories.items
    for n in range(1, MAX_CATEGORIES + 1):
        _write_category_row(ws, ctx, n, *_category_identity(cats, n))
    _write_orb_block(ws)


def _write_catinput_headers(ws):
    """Header labels verbatim. Row-1 formula cells (='Quote 1'!...) are SKIPPED so the workbook
    opens clean; their computed values are written by _write_catinput_row1_values."""
    for c, v in L.ROW1.items():
        if isinstance(v, str) and v.startswith("="):
            continue
        ws.cell(row=1, column=c, value=v)
    for c, v in L.ROW2.items():
        ws.cell(row=2, column=c, value=v)
    for c, v in L.ROW3.items():
        ws.cell(row=3, column=c, value=v)


def _category_identity(cats, n):
    """(is_real, name, code) for spine row n (1-based). Rows beyond the scheme's real
    categories are padding: positional name and code 1000..1019."""
    if n <= len(cats):
        cat = cats[n - 1]
        return True, cat.name or f"Category {cat.code}", cat.code
    return False, f"Category {n}", FIRST_CATEGORY_CODE + (n - 1)


def _write_category_row(ws, ctx, n, real, cat_name, cat_code):
    """One category row: number, presence matrix B..Q, then every product-block column.
    Padding rows get template defaults and 'No' presence so no downstream formula reads a blank."""
    row = L.CAT_ROW0 + n
    ws.cell(row=row, column=1, value=n)
    for c in range(2, 18):   # DC Risk has no product -> always No; padding categories -> No
        code = PRESENCE_TO_CODE.get(L.ROW3.get(c))
        on = real and bool(code) and ctx.quote.is_allocated(code, cat_code)
        ws.cell(row=row, column=c, value="Yes" if on else "No")
    for c, (code, variant) in ctx.blocks.items():
        label = L.ROW3.get(c)
        if not label:
            continue
        value = _block_cell_value(ctx, c, label, code, variant, real, cat_name, cat_code)
        if value is not _NO_WRITE:
            _write_input_cell(ws, row, c, value)


def _block_cell_value(ctx, c, label, code, variant, real, cat_name, cat_code):
    """Value for one product-block cell, or _NO_WRITE to leave it untouched."""
    quote = ctx.quote
    allocated = real and quote.is_allocated(code, cat_code)
    active = allocated and (variant is None or quote.variant_of(code) == variant)
    if label == "Category Name":
        # LSDB/CI 'clear-opposite': with a chosen variant, the OTHER variant block's name is
        # blanked (the workbook's WriteTile behaviour) so the scheme's variant is unambiguous.
        blank_opposite = variant is not None and allocated and quote.variant_of(code) != variant
        return "" if blank_opposite else cat_name
    if label == "Category Flag":
        return cat_code
    if label in _SKIP_LABELS or c in _FC_PARENT_COLS:
        return _NO_WRITE
    bd_map = _BD_MAPS.get(code)
    if bd_map is not None and c in bd_map:
        return _benefit_detail_cell(ctx, code, bd_map[c], cat_code, active)
    return _flat_field_cell(ctx, c, label, code, variant, cat_code, active)


def _benefit_detail_cell(ctx, code, path, cat_code, active):
    """GIP / TIP / Ext-FC benefit-block column, read from the rich editor (benefit_details).
    Ext-FC population figures are always the live-computed scheme-wide values when known."""
    if code == "Extended Family Cover":
        override = ctx.extfc_overrides.get(path)
        if override is not None:
            return override
    return _bd_value(ctx.detail_for(code, cat_code, active), path)


def _flat_field_cell(ctx, c, label, code, variant, cat_code, active):
    """A flat product field (the Category Inputs mirror). Locked benefit multiple -> empty
    (written as None). Unset/optional -> template default, then a typed placeholder."""
    prod = products.get(code)
    obj = (ctx.quote.benefit(code, cat_code) if active else None) \
        or _default_benefit(code, variant, ctx.default_cache)
    attr = _attr_for(label)
    raw = getattr(obj, attr, None) if obj is not None else None
    if active and _is_locked_multiple(prod, variant, obj, attr):
        return None
    if raw is None or raw == "":
        val = L.CATINPUT_DEFAULTS.get(c)
        if val is None or val == "":
            val = _label_default(label)
        return val
    return _field_value(prod, obj, attr)


def _write_orb_block(ws):
    """ORB block (rows 25-46): headers + category numbers + typed placeholders. ORB rating
    values are NOT YET MAPPED to the app model (awaiting the row 27-46 spec)."""
    for c, v in L.ORB25.items():
        ws.cell(row=25, column=c, value=v)
    for c, v in L.ORB26.items():
        ws.cell(row=26, column=c, value=v)
    for n in range(1, MAX_CATEGORIES + 1):
        row = L.ORB_ROW0 + n
        ws.cell(row=row, column=1, value=n)
        for c, hdr in L.ORB26.items():
            if c == 1:
                continue
            v = _label_default(hdr)
            ws.cell(row=row, column=c, value=v if v != "" else "None")


# ---- Scheme Details - Save ----
_SD_CODE_HDR = {  # "Scheme Code -X" header -> app product code
    "Scheme Code -GLA": "GLA", "Scheme Code -LSDB": "LSDB", "Scheme Code -CI": "CI",
    "Scheme Code -Spouse - GLA": "Spouse - GLA", "Scheme Code -Spouse - LSDB": "Spouse - LSDB",
    "Scheme Code -Terminal Illness Cover": "Terminal Illness Cover", "Scheme Code -Accidental Death": "Accidental Death",
    "Scheme Code -Accidental Disability": "Accidental Disability", "Scheme Code -Dismemberment": "Dismemberment",
    "Scheme Code -Spouses & Childrens Income Cover": "Spouses & Children's Income Cover",
    "Scheme Code -Educate a Child": "Education", "Scheme Code -FC": "FC",
    "Scheme Code -Extended Family Cover": "Extended Family Cover", "Scheme Code -GIP": "GIP", "Scheme Code -TIP": "TIP",
}
_SD_PRESENCE_HDR = {  # product Yes/No columns (BN..CB) header -> code
    "GLA": "GLA", "LSDB": "LSDB", "CI": "CI", "Spouse - GLA": "Spouse - GLA", "Spouse - LSDB": "Spouse - LSDB",
    "Terminal Illness Cover": "Terminal Illness Cover", "Accidental Death": "Accidental Death",
    "Accidental Disability": "Accidental Disability", "Dismemberment": "Dismemberment",
    "Spouses & Childrens Income Cover": "Spouses & Children's Income Cover", "Educate a Child": "Education",
    "FC": "FC", "Extended Family Cover": "Extended Family Cover", "GIP": "GIP", "TIP": "TIP",
}


def _yes_no(flag):
    return "Yes" if flag else "No"


# Scheme Details - Save row-2 header -> value from the quote's SchemeInputs.
_SD_FIELD_GETTERS = {
    "Quote Type": lambda s: s.quote_type,
    "Quote Group": lambda s: s.quote_group,
    "Quote Number": lambda s: s.quote_number or 1,
    "Doer": lambda s: s.doer,
    "Checker": lambda s: s.checker,
    "Scheme Name": lambda s: s.scheme_name,
    "Effective date of Data": lambda s: s.effective_date_of_data or s.commencement,
    "Commencement Date": lambda s: s.commencement,
    "Calculation Date": lambda s: s.calc_date,
    "Intermediary": lambda s: s.intermediary,
    "Broker Name": lambda s: s.broker,
    "Client Manager": lambda s: s.client_manager,
    "Branch": lambda s: s.branch,
    "Alexander Forbes Scheme": lambda s: _yes_no(s.alexander_forbes_scheme),
    "Country Scale": lambda s: s.commission_scale_country,
    "Region": lambda s: s.country,
    "% Comm Applied": lambda s: s.pct_commission_applied,
    "Initial Commission": lambda s: _yes_no(s.initial_commission),
    "Collection Commission": lambda s: _yes_no(s.collection_commission),
    "Collection Fee % of API": lambda s: s.collection_fee_pct_api,
    "Include VAT on Commission": lambda s: _yes_no(s.include_vat_on_commission),
    "Namibian Stamp Duty": lambda s: _yes_no(s.namibian_stamp_duty),
    "Premium Frequency": lambda s: s.premium_frequency,
    "Fee Structure": lambda s: s.fee_structure,
    "Annual Rand fee per scheme - GLA": lambda s: s.gla_annual_rand_fee,
    "Admin fee % of API - GLA": lambda s: s.gla_admin_fee_pct_api,
    "Salary Definition": lambda s: s.salary_definition,
    "Primary": lambda s: s.industry,
    "Secondary": lambda s: s.secondary_industry,
}
_SD_PRESENCE_COLS = range(66, 81)   # BN..CB product Yes/No block


def _scheme_detail_value(c, hdr, quote):
    """Row-3 value for one Scheme Details column, or None to keep the template default."""
    getter = _SD_FIELD_GETTERS.get(hdr)
    if getter is not None:
        return getter(quote.scheme)
    if hdr in _SD_CODE_HDR:
        return quote.scheme_codes.get(_SD_CODE_HDR[hdr]) or None
    if c in _SD_PRESENCE_COLS and hdr in _SD_PRESENCE_HDR:
        return _yes_no(quote.selection.is_on(_SD_PRESENCE_HDR[hdr]))
    return None


def _write_scheme_details(ws, state, quote):
    """Scheme Details - Save: title, row-2 headers, row-3 template constants, then the values
    mapped from this quote's own scheme sheet (a blank/None value keeps the template default)."""
    ws.cell(row=1, column=1, value="Scheme Details")
    for c, hdr in L.SD_ROW2.items():
        ws.cell(row=2, column=c, value=hdr)
    for c, v in L.SD_DEFAULTS.items():        # template numeric constants
        ws.cell(row=3, column=c, value=v)
    for c, hdr in L.SD_ROW2.items():
        val = _scheme_detail_value(c, hdr, quote)
        if val is not None and val != "":
            _write_input_cell(ws, 3, c, val)


# ---- Member Data sheets ----
# Columns come from member_data.MEMBER_SHEET_COLUMNS (the real Tender Summary per-sheet
# layout). Input columns are filled; CALCULATED cover columns (attr=None) get their header
# and are left blank (the pricing engine fills them downstream). E1 carries the sheet status.
from rules.member_data import MEMBER_SHEET_COLUMNS, MASTER_SHEET, ALL_SHEETS


def _write_member_sheet(ws, cols, rows):
    ws["E1"] = "Not Checked"
    for c, (_, header, _kind) in enumerate(cols, start=1):
        ws.cell(row=2, column=c, value=header)
    out = 3
    for m in rows:
        if m.is_blank():
            continue
        for c, (attr, _header, _kind) in enumerate(cols, start=1):
            if attr is not None:
                _write_input_cell(ws, out, c, _cell(m, attr))
        out += 1


# 2026-10-08 SCHEME DETAILS - SAVE: match the Tech Tool's sheet so the pricing engine's ctr_loader_v2
# can read it. The engine requires the sheet to be named exactly "Scheme Details - Save", and finds the
# Rating Selections / Pricing Basis / Fees Priced blocks by the row-1 labels below ("Structre" is the
# Tech Tool's own spelling - keep it). LSDB and CI carry their variant text in the rating block.
_SD_SHEET_NAME = "Scheme Details - Save"
_SD_ROW1_MARKERS = {32: "Commission Structre", 39: "Fee Structure", 49: "Rating Selections",
                    81: "Pricing Basis", 96: "Fees Priced", 111: "Add eSwatini"}
_SD_BASIC_FEE_LABELS = ["GLA", "LSDB", "CI", "Spouse - GLA", "Spouse - LSDB", "Terminal Illness Cover",
                        "Accidental Death", "Accidental Disability", "Dismemberment",
                        "Spouses & Childrens Income Cover", "Educate a Child", "FC",
                        "Extended Family Cover", "GIP", "TIP"]
# Tech Tool: Outsource Fees 'Basic Fee % (Excl VAT)' = 0.0 for every product in all real CTRs seen so far.
_SD_BASIC_FEE_DEFAULT = 0.0
_SD_VARIANT_PRODUCTS = ("LSDB", "CI")
_SD_VARIANT_TEXT = {"accelerator": "Accelerator", "standalone": "Standalone"}


def _write_scheme_details_extras(ws, state, quote):
    for c, label in _SD_ROW1_MARKERS.items():
        ws.cell(row=1, column=c, value=label)
    for c in range(66, 81):                      # product Yes/No block: LSDB / CI hold their variant
        hdr = ws.cell(row=2, column=c).value
        if hdr in _SD_VARIANT_PRODUCTS and ws.cell(row=3, column=c).value == "Yes":
            txt = _SD_VARIANT_TEXT.get(quote.variant_of(hdr))
            if txt:
                ws.cell(row=3, column=c, value=txt)
    ws.cell(row=4, column=1, value="Jigsaw/TSA Basic Fees")
    for i, label in enumerate(_SD_BASIC_FEE_LABELS, start=1):
        ws.cell(row=5, column=i, value=label)
        ws.cell(row=6, column=i, value=_SD_BASIC_FEE_DEFAULT)


def export_ctr(state, quote, path):
    """
    Build and save one quote's CTR workbook at `path`.

    The complete current quote.members book is captured as Final immediately
    before export. The hash is checked again after workbook construction/save
    to prove export did not mutate the member dataset.
    """
    from openpyxl import Workbook
    from core.member_lineage import (
        capture_final_snapshot,
        hash_member_book,
        verify_final_snapshot,
    )

    final_snapshot = capture_final_snapshot(
        quote,
        capture_reason="ctr_export",
    )

    if not verify_final_snapshot(quote):
        raise ValueError(
            "CTR export: Final member-book snapshot failed "
            "verification before export."
        )

    before_hash = final_snapshot[
        "member_book_hash"
    ]

    wb = Workbook()
    wb.remove(wb.active)

    _sd = wb.create_sheet(_SD_SHEET_NAME)

    _write_scheme_details(
        _sd,
        state,
        quote,
    )

    _write_scheme_details_extras(
        _sd,
        state,
        quote,
    )

    _write_catinput(
        wb.create_sheet("CatInput-Save"),
        state,
        quote,
    )

    for sheet in ALL_SHEETS:
        cols = MEMBER_SHEET_COLUMNS[sheet]

        _write_member_sheet(
            wb.create_sheet(sheet),
            cols,
            quote.members.get(sheet, []),
        )

    wb.save(path)

    after_hash = hash_member_book(
        quote.members
    )

    if after_hash != before_hash:
        raise ValueError(
            "CTR export mutated the Final member dataset."
        )

    if not verify_final_snapshot(quote):
        raise ValueError(
            "CTR export: Final member-book snapshot failed "
            "verification after export."
        )

    return path
# built-by: lockedblank
# built-by: sdsave
