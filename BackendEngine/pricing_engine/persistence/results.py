"""Member-level and aggregate pricing-result persistence."""

from __future__ import annotations

import json
import pyodbc
from dataclasses import dataclass, fields
from decimal import (
    Decimal,
    InvalidOperation,
    ROUND_HALF_UP,
)
from numbers import Number
from typing import Any, Sequence
from uuid import UUID

from .hashing import validate_sha256_hex


MONEY_QUANTUM = Decimal("0.0001")
RATE_QUANTUM = Decimal("0.0000000001")
AGE_QUANTUM = Decimal("0.0001")
ANNUITY_QUANTUM = Decimal("0.00000001")


def _uuid_text(value: UUID | str) -> str:
    """Return a canonical lowercase UUID string."""
    return str(UUID(str(value)))


def _optional_uuid_text(
    value: UUID | str | None,
) -> str | None:
    return None if value is None else _uuid_text(value)


def _required_text(
    value: str,
    field: str,
    *,
    max_length: int,
) -> str:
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


def _as_decimal(
    value: Decimal | Number | str | None,
    *,
    field: str,
) -> Decimal | None:
    """Convert numeric input without binary-float artifacts.

    Floats are converted through ``str`` so 0.1 becomes Decimal("0.1"),
    rather than the full binary representation.
    """
    if value is None:
        return None

    if isinstance(value, bool):
        raise TypeError(f"{field} must be numeric, not boolean")

    if isinstance(value, Decimal):
        result = value
    elif isinstance(value, float):
        result = Decimal(str(value))
    elif isinstance(value, Number):
        result = Decimal(str(value))
    elif isinstance(value, str):
        stripped = value.strip()

        if not stripped:
            raise ValueError(f"{field} must not be empty")

        try:
            result = Decimal(stripped)
        except InvalidOperation as exc:
            raise ValueError(
                f"{field} must be numeric"
            ) from exc
    else:
        raise TypeError(
            f"{field} must be Decimal, number, string, or None"
        )

    if not result.is_finite():
        raise ValueError(f"{field} must be finite")

    return result


def quantize_decimal(
    value: Decimal | Number | str | None,
    *,
    field: str,
    quantum: Decimal,
) -> Decimal | None:
    """Apply the persisted SQL precision using ROUND_HALF_UP."""
    decimal_value = _as_decimal(
        value,
        field=field,
    )

    if decimal_value is None:
        return None

    try:
        return decimal_value.quantize(
            quantum,
            rounding=ROUND_HALF_UP,
        )
    except InvalidOperation as exc:
        raise ValueError(
            f"{field} exceeds the supported decimal precision"
        ) from exc


def money(
    value: Decimal | Number | str | None,
    field: str,
) -> Decimal | None:
    return quantize_decimal(
        value,
        field=field,
        quantum=MONEY_QUANTUM,
    )


def rate(
    value: Decimal | Number | str | None,
    field: str,
) -> Decimal | None:
    return quantize_decimal(
        value,
        field=field,
        quantum=RATE_QUANTUM,
    )


def age(
    value: Decimal | Number | str | None,
    field: str,
) -> Decimal | None:
    return quantize_decimal(
        value,
        field=field,
        quantum=AGE_QUANTUM,
    )


def annuity(
    value: Decimal | Number | str | None,
    field: str,
) -> Decimal | None:
    return quantize_decimal(
        value,
        field=field,
        quantum=ANNUITY_QUANTUM,
    )


def canonical_json_text(
    value: str | None,
    *,
    field: str,
) -> str | None:
    """Validate and canonicalize SQL Server 2017-compatible JSON."""
    if value is None:
        return None

    if not isinstance(value, str):
        raise TypeError(f"{field} must be a JSON string")

    try:
        decoded = json.loads(value)
    except json.JSONDecodeError as exc:
        raise ValueError(
            f"{field} must contain valid JSON"
        ) from exc

    # SQL Server 2017 ISJSON(column)=1 accepts objects/arrays.
    if not isinstance(decoded, (dict, list)):
        raise ValueError(
            f"{field} must contain a JSON object or array"
        )

    return json.dumps(
        decoded,
        ensure_ascii=False,
        sort_keys=True,
        separators=(",", ":"),
    )


@dataclass(frozen=True, slots=True)
class MemberPricingResult:
    run_quote_id: UUID | str
    run_member_id: int
    quote_product_id: UUID | str
    category_config_id: UUID | str | None = None
    rate_basic: Decimal | Number | str | None = None
    pre_tax_cover: Decimal | Number | str | None = None
    total_cover: Decimal | Number | str | None = None
    technical_premium: Decimal | Number | str | None = None
    co_premium: Decimal | Number | str | None = None
    waiver_premium: Decimal | Number | str | None = None
    prb_premium: Decimal | Number | str | None = None
    qx: Decimal | Number | str | None = None
    profit_margin_amount: Decimal | Number | str | None = None
    total_annual_premium: Decimal | Number | str | None = None
    reporting_incidence: Decimal | Number | str | None = None
    result_json: str | None = None

    def __post_init__(self) -> None:
        _uuid_text(self.run_quote_id)
        _uuid_text(self.quote_product_id)
        _optional_uuid_text(self.category_config_id)

        if self.run_member_id < 1:
            raise ValueError("run_member_id must be >= 1")

        for name in (
            "pre_tax_cover",
            "total_cover",
            "technical_premium",
            "co_premium",
            "waiver_premium",
            "prb_premium",
            "profit_margin_amount",
            "total_annual_premium",
        ):
            money(
                getattr(self, name),
                name,
            )

        for name in (
            "rate_basic",
            "qx",
            "reporting_incidence",
        ):
            rate(
                getattr(self, name),
                name,
            )

        canonical_json_text(
            self.result_json,
            field="result_json",
        )


@dataclass(frozen=True, slots=True)
class AggregatePricingResult:
    run_quote_id: UUID | str
    quote_product_id: UUID | str
    quote_context_code: str
    number_of_members: int
    config_hash: str
    category_config_id: UUID | str | None = None
    gross_premium: Decimal | Number | str | None = None
    net_premium: Decimal | Number | str | None = None
    admin_fees: Decimal | Number | str | None = None
    profit_fees: Decimal | Number | str | None = None
    co_premium: Decimal | Number | str | None = None
    ctc_premium: Decimal | Number | str | None = None
    pro_premium: Decimal | Number | str | None = None
    average_age: Decimal | Number | str | None = None
    gender_split_json: str | None = None
    total_salary: Decimal | Number | str | None = None
    total_cover: Decimal | Number | str | None = None
    incidence_tech: Decimal | Number | str | None = None
    acaf_tech: Decimal | Number | str | None = None
    annuity_tech: Decimal | Number | str | None = None

    def __post_init__(self) -> None:
        _uuid_text(self.run_quote_id)
        _uuid_text(self.quote_product_id)
        _optional_uuid_text(self.category_config_id)

        _required_text(
            self.quote_context_code,
            "quote_context_code",
            max_length=50,
        )

        if self.number_of_members < 0:
            raise ValueError(
                "number_of_members must be >= 0"
            )

        validate_sha256_hex(
            self.config_hash,
            field="config_hash",
        )

        for name in (
            "gross_premium",
            "net_premium",
            "admin_fees",
            "profit_fees",
            "co_premium",
            "ctc_premium",
            "pro_premium",
            "total_salary",
            "total_cover",
        ):
            money(
                getattr(self, name),
                name,
            )

        for name in (
            "incidence_tech",
            "acaf_tech",
        ):
            rate(
                getattr(self, name),
                name,
            )

        age(
            self.average_age,
            "average_age",
        )

        annuity(
            self.annuity_tech,
            "annuity_tech",
        )

        canonical_json_text(
            self.gender_split_json,
            field="gender_split_json",
        )


def add_member_pricing_result(
    cursor,
    record: MemberPricingResult,
) -> int:
    """Insert one member-level pricing fact row."""
    row = cursor.execute(
        """
        INSERT INTO pricing.member_pricing_result (
            run_quote_id,
            run_member_id,
            quote_product_id,
            category_config_id,
            rate_basic,
            pre_tax_cover,
            total_cover,
            technical_premium,
            co_premium,
            waiver_premium,
            prb_premium,
            qx,
            profit_margin_amount,
            total_annual_premium,
            reporting_incidence,
            result_json
        )
        OUTPUT INSERTED.member_pricing_result_id
        VALUES (
            ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?
        )
        """,
        _uuid_text(record.run_quote_id),
        record.run_member_id,
        _uuid_text(record.quote_product_id),
        _optional_uuid_text(record.category_config_id),
        rate(record.rate_basic, "rate_basic"),
        money(record.pre_tax_cover, "pre_tax_cover"),
        money(record.total_cover, "total_cover"),
        money(
            record.technical_premium,
            "technical_premium",
        ),
        money(record.co_premium, "co_premium"),
        money(
            record.waiver_premium,
            "waiver_premium",
        ),
        money(record.prb_premium, "prb_premium"),
        rate(record.qx, "qx"),
        money(
            record.profit_margin_amount,
            "profit_margin_amount",
        ),
        money(
            record.total_annual_premium,
            "total_annual_premium",
        ),
        rate(
            record.reporting_incidence,
            "reporting_incidence",
        ),
        canonical_json_text(
            record.result_json,
            field="result_json",
        ),
    ).fetchone()

    if row is None:
        raise RuntimeError(
            "SQL Server did not return member_pricing_result_id"
        )

    return int(row.member_pricing_result_id)


def add_aggregate_pricing_result(
    cursor,
    record: AggregatePricingResult,
) -> int:
    """Insert one category/product aggregate pricing result."""
    row = cursor.execute(
        """
        INSERT INTO pricing.pricing_result (
            run_quote_id,
            quote_product_id,
            category_config_id,
            quote_context_code,
            gross_premium,
            net_premium,
            admin_fees,
            profit_fees,
            co_premium,
            ctc_premium,
            pro_premium,
            average_age,
            number_of_members,
            gender_split_json,
            total_salary,
            total_cover,
            incidence_tech,
            acaf_tech,
            annuity_tech,
            config_hash
        )
        OUTPUT INSERTED.pricing_result_id
        VALUES (
            ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?
        )
        """,
        _uuid_text(record.run_quote_id),
        _uuid_text(record.quote_product_id),
        _optional_uuid_text(record.category_config_id),
        record.quote_context_code.strip(),
        money(record.gross_premium, "gross_premium"),
        money(record.net_premium, "net_premium"),
        money(record.admin_fees, "admin_fees"),
        money(record.profit_fees, "profit_fees"),
        money(record.co_premium, "co_premium"),
        money(record.ctc_premium, "ctc_premium"),
        money(record.pro_premium, "pro_premium"),
        age(record.average_age, "average_age"),
        record.number_of_members,
        canonical_json_text(
            record.gender_split_json,
            field="gender_split_json",
        ),
        money(record.total_salary, "total_salary"),
        money(record.total_cover, "total_cover"),
        rate(record.incidence_tech, "incidence_tech"),
        rate(record.acaf_tech, "acaf_tech"),
        annuity(record.annuity_tech, "annuity_tech"),
        validate_sha256_hex(
            record.config_hash,
            field="config_hash",
        ),
    ).fetchone()

    if row is None:
        raise RuntimeError(
            "SQL Server did not return pricing_result_id"
        )

    return int(row.pricing_result_id)



def _prepare_member_pricing_result_row(
    record: MemberPricingResult,
) -> tuple:
    """Validate and normalize exactly as the single-row adapter does."""
    # Reconstructing the immutable dataclass runs its complete
    # __post_init__ validation before any SQL is attempted.
    validated = MemberPricingResult(
        run_quote_id=record.run_quote_id,
        run_member_id=record.run_member_id,
        quote_product_id=record.quote_product_id,
        category_config_id=record.category_config_id,
        rate_basic=record.rate_basic,
        pre_tax_cover=record.pre_tax_cover,
        total_cover=record.total_cover,
        technical_premium=record.technical_premium,
        co_premium=record.co_premium,
        waiver_premium=record.waiver_premium,
        prb_premium=record.prb_premium,
        qx=record.qx,
        profit_margin_amount=record.profit_margin_amount,
        total_annual_premium=record.total_annual_premium,
        reporting_incidence=record.reporting_incidence,
        result_json=record.result_json,
    )

    return (
        _uuid_text(validated.run_quote_id),
        validated.run_member_id,
        _uuid_text(validated.quote_product_id),
        _optional_uuid_text(
            validated.category_config_id
        ),
        rate(
            validated.rate_basic,
            "rate_basic",
        ),
        money(
            validated.pre_tax_cover,
            "pre_tax_cover",
        ),
        money(
            validated.total_cover,
            "total_cover",
        ),
        money(
            validated.technical_premium,
            "technical_premium",
        ),
        money(
            validated.co_premium,
            "co_premium",
        ),
        money(
            validated.waiver_premium,
            "waiver_premium",
        ),
        money(
            validated.prb_premium,
            "prb_premium",
        ),
        rate(
            validated.qx,
            "qx",
        ),
        money(
            validated.profit_margin_amount,
            "profit_margin_amount",
        ),
        money(
            validated.total_annual_premium,
            "total_annual_premium",
        ),
        rate(
            validated.reporting_incidence,
            "reporting_incidence",
        ),
        canonical_json_text(
            validated.result_json,
            field="result_json",
        ),
    )


def add_member_pricing_results_bulk(
    cursor,
    records: Sequence[MemberPricingResult],
    *,
    batch_size: int = 10_000,
) -> int:
    """Persist validated member-price facts with fast executemany."""
    if batch_size < 1:
        raise ValueError(
            "batch_size must be >= 1"
        )

    if not records:
        return 0

    # Validate and quantize every row before the first SQL write.
    prepared = [
        _prepare_member_pricing_result_row(
            record
        )
        for record in records
    ]

    statement = """
        INSERT INTO pricing.member_pricing_result (
            run_quote_id,
            run_member_id,
            quote_product_id,
            category_config_id,
            rate_basic,
            pre_tax_cover,
            total_cover,
            technical_premium,
            co_premium,
            waiver_premium,
            prb_premium,
            qx,
            profit_margin_amount,
            total_annual_premium,
            reporting_incidence,
            result_json
        )
        VALUES (
            ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?
        )
    """

    previous_fast = getattr(
        cursor,
        "fast_executemany",
        False,
    )

    # fast_executemany cannot safely infer one Decimal binding from
    # heterogeneous real-CTR rows. Bind the exact SQL Server column
    # precision and scale used by pricing.member_pricing_result.
    result_json_max_length = max(
        (
            len(row[15])
            for row in prepared
            if row[15] is not None
        ),
        default=1,
    )

    try:
        cursor.fast_executemany = True

        cursor.setinputsizes(
            [
                None,  # run_quote_id
                None,  # run_member_id
                None,  # quote_product_id
                None,  # category_config_id
                (
                    pyodbc.SQL_DECIMAL,
                    18,
                    10,
                ),  # rate_basic
                (
                    pyodbc.SQL_DECIMAL,
                    19,
                    4,
                ),  # pre_tax_cover
                (
                    pyodbc.SQL_DECIMAL,
                    19,
                    4,
                ),  # total_cover
                (
                    pyodbc.SQL_DECIMAL,
                    19,
                    4,
                ),  # technical_premium
                (
                    pyodbc.SQL_DECIMAL,
                    19,
                    4,
                ),  # co_premium
                (
                    pyodbc.SQL_DECIMAL,
                    19,
                    4,
                ),  # waiver_premium
                (
                    pyodbc.SQL_DECIMAL,
                    19,
                    4,
                ),  # prb_premium
                (
                    pyodbc.SQL_DECIMAL,
                    18,
                    10,
                ),  # qx
                (
                    pyodbc.SQL_DECIMAL,
                    19,
                    4,
                ),  # profit_margin_amount
                (
                    pyodbc.SQL_DECIMAL,
                    19,
                    4,
                ),  # total_annual_premium
                (
                    pyodbc.SQL_DECIMAL,
                    18,
                    10,
                ),  # reporting_incidence
                (
                    pyodbc.SQL_WVARCHAR,
                    result_json_max_length,
                    0,
                ),
            ]
        )

        for start in range(
            0,
            len(prepared),
            batch_size,
        ):
            cursor.executemany(
                statement,
                prepared[
                    start:
                    start + batch_size
                ],
            )
    finally:
        # setinputsizes() remains attached to a pyodbc cursor and can
        # corrupt a later statement with a different parameter shape.
        # Remove the temporary bulk bindings before returning control.
        cursor.setinputsizes([])
        cursor.fast_executemany = previous_fast

    return len(prepared)
