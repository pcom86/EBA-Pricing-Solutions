"""Validation engine — pure functions on the model, no Qt.
Universal rules (scheme fields, category-name rules) live here.
Field-level product rules live in each product's `validate_fields`.
This is why validation is unit-testable without launching a window."""
import products
from products import rules
from core.models import Issue, SchemeInputs
from core.constants import MAX_QUOTES
from rules.member_data import validate_census, validate_custom_nra
from rules import product_availability as PA
from rules import age_band_integration as AGE_BANDS


def validate_scheme(s: SchemeInputs) -> list:
    out = []
    if not s.scheme_name.strip():
        out.append(Issue("inputs", "scheme_name", -1, "Scheme name is required."))
    if s.commencement is None:
        out.append(Issue("inputs", "commencement", -1, "Commencement date is required."))
    if not s.broker.strip():
        out.append(Issue("inputs", "broker", -1, "Broker name is required."))
    if not s.country.strip():
        out.append(Issue("inputs", "country", -1, "Country is required."))
    # -- added 2026-09-08: these fields became real, TT-sourced dropdowns on the Scheme page
    # (rules/scheme_master_data.py) rather than blank/free-text, so it's now meaningful to
    # require them the same way the Tech Tool's Main Menu does. --
    if not s.doer.strip():
        out.append(Issue("inputs", "doer", -1, "Doer is required."))
    if not s.checker.strip():
        out.append(Issue("inputs", "checker", -1, "Checker is required."))
    if not s.industry.strip():
        out.append(Issue("inputs", "industry", -1, "Industry (primary) is required."))
    if not (1 <= (s.quote_number or 0) <= MAX_QUOTES):
        out.append(Issue("inputs", "quote_number", -1,
                         f"Quote number must be between 1 and {MAX_QUOTES}."))
    # NOTE: secondary_industry is intentionally NOT required here — the Tech Tool's own
    # Secondary Industry dropdown is populated dynamically from Primary Industry and some
    # primary industries only have one/few valid secondary options, so leaving it optional
    # avoids blocking a doer who simply hasn't picked one yet. Revisit if the business
    # confirms it should be mandatory.
    return out


def validate_products(product, categories) -> list:
    """Universal category checks + delegate to the product's own field rules."""
    out = []
    if not categories:
        out.append(Issue(product.code, "", -1, f"Add at least one {product.code} category.", "warn"))
        return out

    seen = set()
    for i, c in enumerate(categories):
        name = getattr(c, "category_name", "") or ""
        if not name.strip():
            out.append(Issue(product.code, "category_name", i, "Category name is required."))
        elif name != name.strip():
            out.append(Issue(product.code, "category_name", i, "Remove leading/trailing spaces."))
        elif name.strip().lower() in seen:
            out.append(Issue(product.code, "category_name", i, "Duplicate category name."))
        seen.add(name.strip().lower())
        # product-specific field rules
        out.extend(product.validate_fields(c, i))
    return out


# --- restructured, quote-centric validation (scheme-wide categories + tick matrix) ---

def validate_categories(categories) -> list:
    """The scheme's shared category spine: names required, trimmed and unique."""
    out = []
    if categories.count == 0:
        out.append(Issue("categories", "", -1, "Add at least one category.", "warn"))
        return out
    seen = set()
    for cat in categories.items:
        name = cat.name or ""
        if not name.strip():
            out.append(Issue("categories", "name", cat.code, "Category name is required."))
        elif name != name.strip():
            out.append(Issue("categories", "name", cat.code, "Remove leading/trailing spaces."))
        elif name.strip().lower() in seen:
            out.append(Issue("categories", "name", cat.code, "Duplicate category name."))
        seen.add(name.strip().lower())
    return out


def validate_quote(scheme, categories, quote, include_members=True) -> list:
    """Validate one whole quote: scheme inputs, the category spine, each selected
    product over its allocated categories (its own field rules), and every member-data
    group. `index` on a product Issue is the category CODE the finding belongs to."""
    out = list(validate_scheme(scheme))
    out += validate_categories(categories)

    # Cross-product availability/dependency rules.
    # Kept independent from Qt so imported and persisted states
    # cannot bypass Setup-page restrictions.
    out += PA.validate_product_dependencies(quote)

    for product in quote.selection.selected():
        allocated = sorted(quote.allocation.get(product.code, set()))
        if not allocated:
            out.append(Issue(product.code, "", -1,
                             f"{product.code} is selected but covers no category.", "warn"))
            continue
        for code in allocated:
            if categories.get(code) is None:
                out.append(Issue(product.code, "", code, "Allocated to a category that no longer exists."))
                continue
            obj = quote.benefit(product.code, code)
            if obj is not None:
                out += product.validate_fields(obj, code)
            # 2026-09-09 (OpenItems #5): rich GIP/TIP benefit_details validation. A no-op
            # for products that don't use the rich editor, or for shapes it doesn't
            # recognise (e.g. Extended Family Cover's ExtFCBenefit — see
            # products.rules.check_benefit_details' own type guard).
            detail = quote.benefit_details.get(product.code, {}).get(code)
            if detail is not None:
                out += rules.check_benefit_details(product.code, detail, code)
                out += rules.check_orb_fields(product.code, detail, code, category=obj)

                # Shared validation for ORB thresholds and
                # Extended Family Cover inclusive ranges.
                out += AGE_BANDS.validate_rich_age_bands(
                    product.code,
                    detail,
                    code,
                )

    # 2026-09-09 (OpenItems #14, business-confirmed): per-member Custom-NRA requirement.
    # Runs regardless of include_members - this checks the per-product member sheets
    # against the category-level NRA setting, which is a different concern from the
    # census's own field-level checks (gender/DOB/salary/etc., which validate_census()
    # already handles and which DO stay gated by include_members below).
    out += validate_custom_nra(quote, categories)

    # 2026-09-10: Premium Refund Option (PRO) validation, completing OpenItems #11. Only
    # checked when the block is actually switched on - an unused quote's still-default PRO
    # fields shouldn't be flagged (mirrors the enabled_when gating used elsewhere).
    if quote.premium_refund.enabled:
        out += rules.check_pro(quote.premium_refund)

    if include_members:
        from rules.member_data import MASTER_SHEET
        out += validate_census(quote.members.get(MASTER_SHEET, []), scheme.calc_date,
                               valid_codes=set(categories.codes()))
    return out
