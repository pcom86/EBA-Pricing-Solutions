"""
Quote-level integration for shared age-band validation.

Translates pure BandIssue findings into the application's Issue format.
No Qt, Excel, parquet, or product-module dependencies.
"""

from __future__ import annotations

from core.models import Issue
from rules import age_band_validation as BAND_RULES


def _to_issue(product_code, category_code, field_prefix, band_issue):
    """Translate one structured BandIssue into an application Issue."""

    if band_issue.row < 0:
        field = field_prefix
    else:
        suffix = (
            band_issue.fields[0]
            if band_issue.fields
            else ""
        )

        field = (
            f"{field_prefix}."
            f"{band_issue.row}."
            f"{suffix}"
        ).rstrip(".")

    return Issue(
        product_code,
        field,
        category_code,
        band_issue.message,
    )


def validate_extfc_bands(product_code, detail, category_code):
    """Validate Extended Family Cover parent and family bands."""

    out = []

    for attr in (
        "parent_bands",
        "family_bands",
    ):
        bands = getattr(detail, attr, None)

        if bands is None:
            continue

        findings = BAND_RULES.validate_inclusive_ranges(
            bands,
            start_attr="start_age",
            end_attr="end_age",
            value_attrs=("cover",),
            require_at_least_one=False,
            require_whole_ages=True,
            allow_gaps=True,
        )

        out.extend(
            _to_issue(
                product_code,
                category_code,
                attr,
                finding,
            )
            for finding in findings
        )

    return out


def validate_orb_age_bands(product_code, detail, category_code):
    """Validate ORB ordered inclusive upper-age thresholds."""

    bands = getattr(detail, "age_bands", None)

    if bands is None:
        return []

    findings = BAND_RULES.validate_increasing_thresholds(
        bands,
        value_attr="start_age",
        require_at_least_one=False,
        require_whole_ages=False,
    )

    return [
        _to_issue(
            product_code,
            category_code,
            "age_bands",
            finding,
        )
        for finding in findings
    ]


def validate_rich_age_bands(product_code, detail, category_code):
    """Dispatch according to the rich-detail object's band structure."""

    if detail is None:
        return []

    if (
        hasattr(detail, "parent_bands")
        or hasattr(detail, "family_bands")
    ):
        return validate_extfc_bands(
            product_code,
            detail,
            category_code,
        )

    if hasattr(detail, "age_bands"):
        return validate_orb_age_bands(
            product_code,
            detail,
            category_code,
        )

    return []
