"""
Product availability / dependency rules.

Pure model logic:
    - no Qt
    - no Excel
    - no mutation

Used by:
    - SetupPage for proactive UI availability
    - validation.py for persisted/imported invalid states

Rules implemented:

Tech Tool parity:
    Terminal Illness Cover requires GLA.
    Accidental Death requires GLA.
    Accidental Disability requires GLA.
    Dismemberment requires GLA.

Business rule:
    LSDB Accelerator requires GLA.
    CI Accelerator requires GLA.

"Selected" means the product has at least one allocated category,
matching Quote/Selection's existing product-in-scope semantics.
"""

from core.models import Issue


GLA_DEPENDENT_PRODUCTS = frozenset({
    "Terminal Illness Cover",
    "Accidental Death",
    "Accidental Disability",
    "Dismemberment",
})

GLA_DEPENDENT_ACCELERATORS = frozenset({
    "LSDB",
    "CI",
})


def product_selected(quote, product_code):
    """True when the product has at least one allocated category."""
    return bool(quote.allocation.get(product_code, set()))


def gla_selected(quote):
    """True when GLA has at least one allocated category."""
    return product_selected(quote, "GLA")


def product_available(quote, product_code):
    """Whether a product may be newly allocated in Setup."""
    if product_code in GLA_DEPENDENT_PRODUCTS:
        return gla_selected(quote)

    return True


def product_unavailable_reason(quote, product_code):
    """Human-readable reason for a disabled product."""
    if (
        product_code in GLA_DEPENDENT_PRODUCTS
        and not gla_selected(quote)
    ):
        return "Requires GLA to be selected first."

    return ""


def variant_available(quote, product_code, variant_key):
    """Whether a variant may be chosen in Setup."""
    if (
        product_code in GLA_DEPENDENT_ACCELERATORS
        and variant_key == "accelerator"
    ):
        return gla_selected(quote)

    return True


def variant_unavailable_reason(quote, product_code, variant_key):
    if (
        product_code in GLA_DEPENDENT_ACCELERATORS
        and variant_key == "accelerator"
        and not gla_selected(quote)
    ):
        return f"{product_code} Accelerator requires GLA."

    return ""


def validate_product_dependencies(quote):
    """Return Issues for invalid persisted/imported dependency states.

    This does not mutate or automatically repair state.
    """
    out = []

    has_gla = gla_selected(quote)

    if not has_gla:

        for code in sorted(GLA_DEPENDENT_PRODUCTS):
            if product_selected(quote, code):
                out.append(
                    Issue(
                        code,
                        "",
                        -1,
                        f"{code} requires GLA."
                    )
                )

        for code in sorted(GLA_DEPENDENT_ACCELERATORS):
            if (
                product_selected(quote, code)
                and quote.variant_of(code) == "accelerator"
            ):
                out.append(
                    Issue(
                        code,
                        "variant",
                        -1,
                        f"{code} Accelerator requires GLA."
                    )
                )

    return out
