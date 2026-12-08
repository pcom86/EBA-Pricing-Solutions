"""Immutable quote and quote-configuration persistence."""

from __future__ import annotations

import json
from dataclasses import dataclass
from datetime import date
from typing import Mapping
from uuid import UUID, uuid4

from .hashing import validate_sha256_hex


def _uuid_text(value: UUID | str) -> str:
    """Return a canonical lowercase UUID string."""
    return str(UUID(str(value)))


def _require_text(value: str, field: str, *, max_length: int) -> str:
    if not isinstance(value, str):
        raise TypeError(f"{field} must be a string")

    normalized = value.strip()

    if not normalized:
        raise ValueError(f"{field} must not be empty")

    if len(normalized) > max_length:
        raise ValueError(
            f"{field} must not exceed {max_length} characters"
        )

    return normalized


def canonical_json(value: Mapping | list) -> str:
    """Serialize configuration deterministically for persistence."""
    return json.dumps(
        value,
        ensure_ascii=False,
        sort_keys=True,
        separators=(",", ":"),
    )


def validate_json_text(value: str, field: str) -> str:
    """Validate JSON and return its compact canonical representation."""
    if not isinstance(value, str):
        raise TypeError(f"{field} must be a JSON string")

    try:
        decoded = json.loads(value)
    except json.JSONDecodeError as exc:
        raise ValueError(f"{field} must contain valid JSON") from exc

    return json.dumps(
        decoded,
        ensure_ascii=False,
        sort_keys=True,
        separators=(",", ":"),
    )


@dataclass(frozen=True, slots=True)
class QuoteVersionRecord:
    quote_id: UUID | str
    version_number: int
    calculation_date: date
    quote_context_code: str
    status_code: str
    config_schema_version: str
    config_hash: str
    commencement_date: date | None = None
    allocator_staff_id: UUID | str | None = None
    doer_staff_id: UUID | str | None = None
    checker_staff_id: UUID | str | None = None
    created_by: UUID | str | None = None

    def __post_init__(self) -> None:
        if self.version_number < 1:
            raise ValueError("version_number must be >= 1")

        _require_text(
            self.quote_context_code,
            "quote_context_code",
            max_length=50,
        )
        _require_text(
            self.status_code,
            "status_code",
            max_length=30,
        )
        _require_text(
            self.config_schema_version,
            "config_schema_version",
            max_length=30,
        )
        validate_sha256_hex(
            self.config_hash,
            field="config_hash",
        )


@dataclass(frozen=True, slots=True)
class QuoteProductRecord:
    quote_version_id: UUID | str
    product_id: int
    config_json: str
    config_schema_version: str
    config_hash: str
    product_variant_id: int | None = None
    is_priced: bool = True
    experience_rated: bool = False
    expressed_over_gla: bool | None = None
    policy_code: str | None = None
    rating_code: str | None = None

    def __post_init__(self) -> None:
        if self.product_id < 1:
            raise ValueError("product_id must be >= 1")

        if self.product_variant_id is not None:
            if self.product_variant_id < 1:
                raise ValueError(
                    "product_variant_id must be >= 1 when supplied"
                )

        validate_json_text(
            self.config_json,
            "config_json",
        )

        _require_text(
            self.config_schema_version,
            "config_schema_version",
            max_length=30,
        )

        validate_sha256_hex(
            self.config_hash,
            field="config_hash",
        )


@dataclass(frozen=True, slots=True)
class CategoryConfigRecord:
    quote_product_id: UUID | str
    scheme_category_id: UUID | str
    config_json: str
    config_schema_version: str
    config_hash: str
    member_type_code: str | None = None
    benefit_type_code: str | None = None

    def __post_init__(self) -> None:
        validate_json_text(
            self.config_json,
            "config_json",
        )

        _require_text(
            self.config_schema_version,
            "config_schema_version",
            max_length=30,
        )

        validate_sha256_hex(
            self.config_hash,
            field="config_hash",
        )


def get_or_create_case(
    cursor,
    *,
    chorus_quote_number: str | None = None,
    chorus_gapq: str | None = None,
    tender_number: str | None = None,
    created_by: UUID | str | None = None,
) -> str:
    """Resolve one business case without mutating existing rows.

    At least one external business identifier is required.
    """
    identifiers = [
        chorus_quote_number,
        chorus_gapq,
        tender_number,
    ]

    if not any(
        value is not None and str(value).strip()
        for value in identifiers
    ):
        raise ValueError(
            "At least one case business identifier is required"
        )

    normalized_quote = (
        None
        if chorus_quote_number is None
        else _require_text(
            chorus_quote_number,
            "chorus_quote_number",
            max_length=30,
        )
    )
    normalized_gapq = (
        None
        if chorus_gapq is None
        else _require_text(
            chorus_gapq,
            "chorus_gapq",
            max_length=30,
        )
    )
    normalized_tender = (
        None
        if tender_number is None
        else _require_text(
            tender_number,
            "tender_number",
            max_length=50,
        )
    )

    row = cursor.execute(
        """
        SELECT case_id
        FROM pricing.case_
        WHERE
            (? IS NOT NULL AND chorus_quote_number = ?)
            OR (? IS NOT NULL AND chorus_gapq = ?)
            OR (? IS NOT NULL AND tender_number = ?)
        """,
        normalized_quote,
        normalized_quote,
        normalized_gapq,
        normalized_gapq,
        normalized_tender,
        normalized_tender,
    ).fetchone()

    if row is not None:
        return _uuid_text(row.case_id)

    case_id = str(uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.case_ (
            case_id,
            chorus_quote_number,
            chorus_gapq,
            tender_number,
            created_by
        )
        VALUES (?, ?, ?, ?, ?)
        """,
        case_id,
        normalized_quote,
        normalized_gapq,
        normalized_tender,
        (
            None
            if created_by is None
            else _uuid_text(created_by)
        ),
    )

    return case_id


def get_or_create_scheme(
    cursor,
    *,
    scheme_business_key: str,
    scheme_name: str,
    case_id: UUID | str | None = None,
    created_by: UUID | str | None = None,
) -> str:
    """Resolve a scheme by its stable business key.

    Existing schemes are returned without updating historical/business
    attributes. Explicit maintenance belongs in a separate command.
    """
    business_key = _require_text(
        scheme_business_key,
        "scheme_business_key",
        max_length=200,
    )
    name = _require_text(
        scheme_name,
        "scheme_name",
        max_length=200,
    )

    row = cursor.execute(
        """
        SELECT scheme_id, scheme_name, case_id
        FROM pricing.scheme
        WHERE scheme_business_key = ?
        """,
        business_key,
    ).fetchone()

    if row is not None:
        if row.scheme_name != name:
            raise ValueError(
                "scheme_business_key already exists with a different "
                "scheme_name"
            )

        if case_id is not None:
            existing_case = (
                None
                if row.case_id is None
                else _uuid_text(row.case_id)
            )
            requested_case = _uuid_text(case_id)

            if existing_case != requested_case:
                raise ValueError(
                    "scheme_business_key already belongs to a different case"
                )

        return _uuid_text(row.scheme_id)

    scheme_id = str(uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.scheme (
            scheme_id,
            case_id,
            scheme_business_key,
            scheme_name,
            created_by
        )
        VALUES (?, ?, ?, ?, ?)
        """,
        scheme_id,
        (
            None
            if case_id is None
            else _uuid_text(case_id)
        ),
        business_key,
        name,
        (
            None
            if created_by is None
            else _uuid_text(created_by)
        ),
    )

    return scheme_id


def create_quote(
    cursor,
    *,
    scheme_id: UUID | str,
    quote_sequence: int,
    quote_type_code: str,
    quote_group_code: str,
    external_quote_number: str | None = None,
    created_by: UUID | str | None = None,
) -> str:
    """Create one durable quote under a scheme."""
    if quote_sequence < 1:
        raise ValueError("quote_sequence must be >= 1")

    quote_type = _require_text(
        quote_type_code,
        "quote_type_code",
        max_length=50,
    )
    quote_group = _require_text(
        quote_group_code,
        "quote_group_code",
        max_length=50,
    )

    quote_id = str(uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.quote (
            quote_id,
            scheme_id,
            quote_sequence,
            external_quote_number,
            quote_type_code,
            quote_group_code,
            created_by
        )
        VALUES (?, ?, ?, ?, ?, ?, ?)
        """,
        quote_id,
        _uuid_text(scheme_id),
        quote_sequence,
        external_quote_number,
        quote_type,
        quote_group,
        (
            None
            if created_by is None
            else _uuid_text(created_by)
        ),
    )

    return quote_id


def create_quote_version(
    cursor,
    record: QuoteVersionRecord,
) -> str:
    """Insert a new immutable quote version."""
    quote_version_id = str(uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.quote_version (
            quote_version_id,
            quote_id,
            version_number,
            calculation_date,
            commencement_date,
            quote_context_code,
            allocator_staff_id,
            doer_staff_id,
            checker_staff_id,
            status_code,
            config_schema_version,
            config_hash,
            created_by
        )
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
        """,
        quote_version_id,
        _uuid_text(record.quote_id),
        record.version_number,
        record.calculation_date,
        record.commencement_date,
        record.quote_context_code.strip(),
        (
            None
            if record.allocator_staff_id is None
            else _uuid_text(record.allocator_staff_id)
        ),
        (
            None
            if record.doer_staff_id is None
            else _uuid_text(record.doer_staff_id)
        ),
        (
            None
            if record.checker_staff_id is None
            else _uuid_text(record.checker_staff_id)
        ),
        record.status_code.strip(),
        record.config_schema_version.strip(),
        validate_sha256_hex(
            record.config_hash,
            field="config_hash",
        ),
        (
            None
            if record.created_by is None
            else _uuid_text(record.created_by)
        ),
    )

    return quote_version_id


def add_quote_input(
    cursor,
    *,
    quote_version_id: UUID | str,
    input_number: int,
    input_role_code: str,
    input_type_code: str,
    input_source_code: str,
    object_id: UUID | str,
    quote_product_id: UUID | str | None = None,
    schema_version: str | None = None,
) -> str:
    """Link an immutable stored object to one quote version."""
    if input_number < 1:
        raise ValueError("input_number must be >= 1")

    quote_input_id = str(uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.quote_input (
            quote_input_id,
            quote_version_id,
            quote_product_id,
            input_number,
            input_role_code,
            input_type_code,
            input_source_code,
            object_id,
            schema_version
        )
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)
        """,
        quote_input_id,
        _uuid_text(quote_version_id),
        (
            None
            if quote_product_id is None
            else _uuid_text(quote_product_id)
        ),
        input_number,
        _require_text(
            input_role_code,
            "input_role_code",
            max_length=50,
        ),
        _require_text(
            input_type_code,
            "input_type_code",
            max_length=50,
        ),
        _require_text(
            input_source_code,
            "input_source_code",
            max_length=50,
        ),
        _uuid_text(object_id),
        schema_version,
    )

    return quote_input_id


def add_quote_product(
    cursor,
    record: QuoteProductRecord,
) -> str:
    """Add one product configuration to one immutable quote version."""
    quote_product_id = str(uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.quote_product (
            quote_product_id,
            quote_version_id,
            product_id,
            product_variant_id,
            is_priced,
            experience_rated,
            expressed_over_gla,
            policy_code,
            rating_code,
            config_json,
            config_schema_version,
            config_hash
        )
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
        """,
        quote_product_id,
        _uuid_text(record.quote_version_id),
        record.product_id,
        record.product_variant_id,
        bool(record.is_priced),
        bool(record.experience_rated),
        record.expressed_over_gla,
        record.policy_code,
        record.rating_code,
        validate_json_text(
            record.config_json,
            "config_json",
        ),
        record.config_schema_version.strip(),
        validate_sha256_hex(
            record.config_hash,
            field="config_hash",
        ),
    )

    return quote_product_id


def add_scheme_category(
    cursor,
    *,
    quote_version_id: UUID | str,
    category_number: int,
    category_name: str,
    category_flag: str | None = None,
) -> str:
    """Add one shared scheme category to one quote version."""
    if category_number < 1:
        raise ValueError("category_number must be >= 1")

    scheme_category_id = str(uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.scheme_category (
            scheme_category_id,
            quote_version_id,
            category_number,
            category_name,
            category_flag
        )
        VALUES (?, ?, ?, ?, ?)
        """,
        scheme_category_id,
        _uuid_text(quote_version_id),
        category_number,
        _require_text(
            category_name,
            "category_name",
            max_length=200,
        ),
        category_flag,
    )

    return scheme_category_id


def add_category_config(
    cursor,
    record: CategoryConfigRecord,
) -> str:
    """Link one product to one category with immutable JSON config."""
    category_config_id = str(uuid4())

    cursor.execute(
        """
        INSERT INTO pricing.category_config (
            category_config_id,
            quote_product_id,
            scheme_category_id,
            member_type_code,
            benefit_type_code,
            config_json,
            config_schema_version,
            config_hash
        )
        VALUES (?, ?, ?, ?, ?, ?, ?, ?)
        """,
        category_config_id,
        _uuid_text(record.quote_product_id),
        _uuid_text(record.scheme_category_id),
        record.member_type_code,
        record.benefit_type_code,
        validate_json_text(
            record.config_json,
            "config_json",
        ),
        record.config_schema_version.strip(),
        validate_sha256_hex(
            record.config_hash,
            field="config_hash",
        ),
    )

    return category_config_id
