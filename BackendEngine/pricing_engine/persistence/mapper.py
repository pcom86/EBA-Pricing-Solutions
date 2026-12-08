"""Pure mapping from current CTR/engine contracts to persistence DTOs.

No SQL access belongs in this module.
"""

from __future__ import annotations

import hashlib
import json
from dataclasses import dataclass, fields
from typing import Any, Mapping

import polars as pl

from ctr_loader.products_registry import PRODUCT_REGISTRY

from .results import MemberPricingResult
from .ext_fc import ExtFCRateResult


PRODUCT_CONFIG_FIELDS = (
    "rating",
    "pricing_basis",
    "fees_priced",
    "basic_fees",
    "profit_refund_loading_by_product",
    "rate_basis_by_product",
    "express_over_gla",
    "category_split",
    "scheme_codes",
)

MEMBER_RESULT_FIELD_MAP = {
    "rate_basic": "rate_basic",
    "pre_tax_cover": "pre_tax_cover",
    "total_cover": "total_cover",
    "basic_technical_premium": "technical_premium",
    "co_premium": "co_premium",
    "waiver_premium": "waiver_premium",
    "prb_premium": "prb_premium",
    "qx": "qx",
    "profit_margin_amount": "profit_margin_amount",
    "total_annual_premium": "total_annual_premium",
    "reporting_incidence": "reporting_incidence",
}

MEMBER_RESULT_JSON_FIELDS = (
    "status",
    "age",
    "nra_final",
    "ceasing_age",
    "product_active",
    "co_pct",
    "reporting_incidence_x_cover",
    "aids_technical_premium",
    "ctc_premium",
    "reinstatement_premium",
    "reporting_over_cease",
)

CORE_CATEGORY_FIELDS = {
    "category_name",
    "category_flag",
    "cover_type",
    "benefit_multiple",
}


@dataclass(frozen=True, slots=True)
class ProductConfigMapping:
    product_key: str
    variant: str
    config_json: str
    config_hash: str


@dataclass(frozen=True, slots=True)
class CategoryConfigMapping:
    product_key: str
    variant: str
    category_number: int
    category_name: str
    category_flag: str | None
    member_type_code: str | None
    benefit_type_code: str | None
    config_json: str
    config_hash: str


def canonical_json(value: Any) -> str:
    return json.dumps(
        value,
        default=str,
        ensure_ascii=False,
        sort_keys=True,
        separators=(",", ":"),
    )


def sha256_text(value: str) -> str:
    return hashlib.sha256(
        value.encode("utf-8")
    ).hexdigest()


def _json_ready(value: Any) -> Any:
    if isinstance(value, Mapping):
        return {
            str(key): _json_ready(child)
            for key, child in value.items()
        }

    if isinstance(value, (list, tuple)):
        return [
            _json_ready(child)
            for child in value
        ]

    return value


def resolve_member_source_role(
    product_key: str,
    ctr,
) -> str:
    """Return the CTR member-frame role used by one product."""
    spec = PRODUCT_REGISTRY[product_key]

    if product_key in {
        "spouse_gla",
        "spouse_lsdb",
    }:
        return (
            "sp_sheet"
            if ctr.scheme.spouse_use_sp_sheet
            else "gla_sheet"
        )

    source = spec.member_source

    known = {
        "Member Data - GLA": "gla_sheet",
        "Member Data - SP": "sp_sheet",
        "Member Data - FC": "fc_sheet",
        "Member Data - Ext FC": "ext_fc_sheet",
        "Member Data - GIP": "gip_sheet",
        "Member Data - TIP": "tip_sheet",
    }

    return known.get(
        source,
        source.strip().lower().replace(" ", "_"),
    )


def resolve_product_variant(
    product_key: str,
    ctr,
) -> str:
    """Mirror the current CTR variant contract without changing it."""
    spec = PRODUCT_REGISTRY[product_key]
    rating = (ctr.scheme.rating or {}).get(
        product_key
    )

    normalized = (
        rating.strip()
        if isinstance(rating, str)
        else rating
    )

    if spec.rating_type == "yes_no":
        return "default"

    if normalized == "Standalone":
        return "standalone"

    if normalized == "Accelerator":
        return "accelerator"

    # Active accel/standalone products have already passed
    # ctr_loader_v2._pick_variant. Preserve that loader default.
    return "accelerator"


def map_product_config(
    ctr,
    product_key: str,
) -> ProductConfigMapping:
    """Map product-level SchemeRecord dictionaries to immutable JSON."""
    payload: dict[str, Any] = {}

    for field_name in PRODUCT_CONFIG_FIELDS:
        source = getattr(
            ctr.scheme,
            field_name,
            None,
        )

        if not isinstance(source, Mapping):
            continue

        if product_key not in source:
            continue

        value = source[product_key]

        if value is not None:
            payload[field_name] = _json_ready(
                value
            )

    variant = resolve_product_variant(
        product_key,
        ctr,
    )

    body = canonical_json(payload)

    return ProductConfigMapping(
        product_key=product_key,
        variant=variant,
        config_json=body,
        config_hash=sha256_text(body),
    )


def _category_indexed_scheme_fields(
    ctr,
    product_key: str,
) -> dict[int, dict[str, Any]]:
    """Extract product-prefixed category dictionaries from SchemeRecord."""
    result: dict[int, dict[str, Any]] = {}

    for field in fields(ctr.scheme):
        value = getattr(
            ctr.scheme,
            field.name,
        )

        if not isinstance(value, dict) or not value:
            continue

        if not all(
            isinstance(key, int)
            for key in value
        ):
            continue

        prefix = (
            "education"
            if product_key in {
                "education_guardian",
                "educate_a_child",
            }
            else product_key
        )

        if not field.name.startswith(
            prefix + "_"
        ):
            continue

        leaf_name = field.name[
            len(prefix) + 1:
        ]

        for category_number, leaf in value.items():
            result.setdefault(
                category_number,
                {},
            )[leaf_name] = _json_ready(leaf)

    # max_cover_per_category uses product -> category -> value,
    # rather than product-prefixed SchemeRecord fields.
    max_cover = getattr(
        ctr.scheme,
        "max_cover_per_category",
        {},
    ) or {}

    product_max_cover = max_cover.get(
        product_key,
        {},
    )

    if isinstance(product_max_cover, dict):
        for category_number, value in (
            product_max_cover.items()
        ):
            result.setdefault(
                int(category_number),
                {},
            )["maximum_cover_amount"] = value

    return result


def map_category_configs(
    ctr,
    product_key: str,
) -> list[CategoryConfigMapping]:
    """Map long-form CatInput plus category-indexed scheme configuration."""
    variant = resolve_product_variant(
        product_key,
        ctr,
    )

    grouped: dict[
        int,
        dict[str, Any],
    ] = {}

    if (
        isinstance(ctr.categories, pl.DataFrame)
        and ctr.categories.height
    ):
        for row in ctr.categories.iter_rows(
            named=True
        ):
            if row["product"] != product_key:
                continue

            row_variant = row.get("variant")

            if (
                row_variant is not None
                and row_variant != variant
            ):
                continue

            category_number = int(
                row["category_number"]
            )

            grouped.setdefault(
                category_number,
                {},
            )[row["field"]] = row["value"]

    indexed = _category_indexed_scheme_fields(
        ctr,
        product_key,
    )

    for category_number, values in (
        indexed.items()
    ):
        grouped.setdefault(
            category_number,
            {},
        ).update(values)

    active = set(
        ctr.active_categories.get(
            product_key,
            (),
        )
    )

    results: list[
        CategoryConfigMapping
    ] = []

    for category_number in sorted(
        grouped
    ):
        if (
            active
            and category_number not in active
        ):
            continue

        values = dict(
            grouped[category_number]
        )

        category_name = str(
            values.pop(
                "category_name",
                f"Category {category_number}",
            )
        )

        raw_flag = values.pop(
            "category_flag",
            None,
        )
        category_flag = (
            None
            if raw_flag is None
            else str(raw_flag)
        )

        member_type = values.pop(
            "member_type",
            None,
        )
        benefit_type = values.pop(
            "benefit_type",
            None,
        )

        body = canonical_json(values)

        results.append(
            CategoryConfigMapping(
                product_key=product_key,
                variant=variant,
                category_number=category_number,
                category_name=category_name,
                category_flag=category_flag,
                member_type_code=(
                    None
                    if member_type is None
                    else str(member_type)
                ),
                benefit_type_code=(
                    None
                    if benefit_type is None
                    else str(benefit_type)
                ),
                config_json=body,
                config_hash=sha256_text(body),
            )
        )

    return results


def member_source_row(
    ctr,
    product_key: str,
    member_no: int,
) -> dict[str, Any]:
    """Resolve the one-based engine member number back to raw CTR source."""
    if member_no < 1:
        raise ValueError(
            "member_no must be >= 1"
        )

    role = resolve_member_source_role(
        product_key,
        ctr,
    )

    if role not in ctr.members:
        raise KeyError(
            f"CTR has no member frame for role {role!r}"
        )

    frame = ctr.members[role]

    index = member_no - 1

    if index >= frame.height:
        raise IndexError(
            f"member_no {member_no} exceeds "
            f"{role} row count {frame.height}"
        )

    return frame.row(
        index,
        named=True,
    )


def map_member_result(
    row: Mapping[str, Any],
    *,
    run_quote_id: str,
    run_member_id: int,
    quote_product_id: str,
    category_config_id: str | None,
) -> MemberPricingResult:
    """Map one existing engine result row without changing engine columns."""
    kwargs: dict[str, Any] = {
        "run_quote_id": run_quote_id,
        "run_member_id": run_member_id,
        "quote_product_id": quote_product_id,
        "category_config_id": category_config_id,
    }

    for engine_name, dto_name in (
        MEMBER_RESULT_FIELD_MAP.items()
    ):
        kwargs[dto_name] = row.get(
            engine_name
        )

    extras = {
        field_name: _json_ready(
            row[field_name]
        )
        for field_name in MEMBER_RESULT_JSON_FIELDS
        if (
            field_name in row
            and row[field_name] is not None
        )
    }

    kwargs["result_json"] = (
        canonical_json(extras)
        if extras
        else None
    )

    return MemberPricingResult(**kwargs)


def map_product_results(
    frame: pl.DataFrame,
    *,
    run_quote_id: str,
    quote_product_id: str,
    run_member_ids: Mapping[int, int],
    category_config_ids: Mapping[int, str],
) -> list[MemberPricingResult]:
    """Map one product's existing priced dataframe into member result DTOs."""
    if "member_no" not in frame.columns:
        raise ValueError(
            "Priced dataframe requires member_no"
        )

    results: list[
        MemberPricingResult
    ] = []

    for row in frame.iter_rows(
        named=True
    ):
        raw_member_no = row.get(
            "member_no"
        )

        if raw_member_no is None:
            continue

        member_no = int(
            raw_member_no
        )

        run_member_id = (
            run_member_ids.get(
                member_no
            )
        )

        if run_member_id is None:
            raise KeyError(
                f"No run_member_id mapped for member_no "
                f"{member_no}"
            )

        category_number = row.get(
            "category_number"
        )

        category_config_id = (
            None
            if category_number is None
            else category_config_ids.get(
                int(category_number)
            )
        )

        results.append(
            map_member_result(
                row,
                run_quote_id=run_quote_id,
                run_member_id=run_member_id,
                quote_product_id=quote_product_id,
                category_config_id=(
                    category_config_id
                ),
            )
        )

    return results


EXT_FC_RESULT_COLUMNS = (
    "category_number",
    "relative_type",
    "band_index",
    "start_age",
    "end_age",
    "cover",
    "risk_premium_per_life_pm",
)


def map_ext_fc_results(
    frame: pl.DataFrame,
    *,
    run_quote_id: str,
    quote_product_id: str,
    category_config_ids: Mapping[int, str],
) -> list[ExtFCRateResult]:
    """Map the engine's non-member Ext-FC rate-card frame."""
    missing = [
        column
        for column in EXT_FC_RESULT_COLUMNS
        if column not in frame.columns
    ]

    if missing:
        raise ValueError(
            "Ext-FC dataframe missing required columns: "
            + ", ".join(missing)
        )

    results = []

    for row in frame.iter_rows(named=True):
        category_number = int(row["category_number"])

        category_config_id = category_config_ids.get(
            category_number
        )

        if category_config_id is None:
            raise KeyError(
                "No category_config_id mapped for Ext-FC "
                f"category {category_number}"
            )

        results.append(
            ExtFCRateResult(
                run_quote_id=run_quote_id,
                quote_product_id=quote_product_id,
                category_config_id=category_config_id,
                relative_type=row["relative_type"],
                band_index=int(row["band_index"]),
                start_age=row["start_age"],
                end_age=row["end_age"],
                cover=row["cover"],
                risk_premium_per_life_pm=row[
                    "risk_premium_per_life_pm"
                ],
            )
        )

    return results
