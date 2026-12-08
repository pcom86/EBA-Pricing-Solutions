"""Persistence contract for Extended Family Cover rate-card results."""

from __future__ import annotations

from dataclasses import dataclass
from decimal import Decimal
from numbers import Number
from uuid import UUID

from .results import age, money, quantize_decimal


RATE_CARD_QUANTUM = Decimal("0.00000001")


def rate_card_value(
    value: Decimal | Number | str,
    field: str,
) -> Decimal:
    result = quantize_decimal(
        value,
        field=field,
        quantum=RATE_CARD_QUANTUM,
    )
    if result is None:
        raise ValueError(f"{field} is required")
    return result


@dataclass(frozen=True, slots=True)
class ExtFCRateResult:
    run_quote_id: UUID | str
    quote_product_id: UUID | str
    category_config_id: UUID | str
    relative_type: str
    band_index: int
    start_age: Decimal | Number | str
    end_age: Decimal | Number | str
    cover: Decimal | Number | str
    risk_premium_per_life_pm: Decimal | Number | str

    def __post_init__(self) -> None:
        if not str(self.relative_type).strip():
            raise ValueError("relative_type must not be empty")

        if self.band_index < 0:
            raise ValueError("band_index must be >= 0")

        start = age(self.start_age, "start_age")
        end = age(self.end_age, "end_age")

        if start is None or end is None:
            raise ValueError("start_age and end_age are required")

        if start < 0:
            raise ValueError("start_age must be >= 0")

        if end < start:
            raise ValueError("end_age must be >= start_age")

        cover = money(self.cover, "cover")
        premium = rate_card_value(
            self.risk_premium_per_life_pm,
            "risk_premium_per_life_pm",
        )

        if cover is None:
            raise ValueError("cover is required")

        if cover < 0:
            raise ValueError("cover must be >= 0")

        if premium < 0:
            raise ValueError(
                "risk_premium_per_life_pm must be >= 0"
            )


def add_ext_fc_rate_result(
    cursor,
    record: ExtFCRateResult,
) -> int:
    row = cursor.execute(
        """
        INSERT INTO pricing.ext_fc_rate_result (
            run_quote_id,
            quote_product_id,
            category_config_id,
            relative_type,
            band_index,
            start_age,
            end_age,
            cover,
            risk_premium_per_life_pm
        )
        OUTPUT INSERTED.ext_fc_rate_result_id
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)
        """,
        str(record.run_quote_id),
        str(record.quote_product_id),
        str(record.category_config_id),
        record.relative_type.strip(),
        record.band_index,
        age(record.start_age, "start_age"),
        age(record.end_age, "end_age"),
        money(record.cover, "cover"),
        rate_card_value(
            record.risk_premium_per_life_pm,
            "risk_premium_per_life_pm",
        ),
    ).fetchone()

    if row is None:
        raise RuntimeError(
            "SQL Server did not return ext_fc_rate_result_id"
        )

    return int(row.ext_fc_rate_result_id)
