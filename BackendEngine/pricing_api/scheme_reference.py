from __future__ import annotations

import json
import os
import re
import sqlite3
import uuid
from collections.abc import Iterator
from contextlib import contextmanager
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

from pricing_api.models import (
    SchemeReferenceImportRequest,
    SchemeReferenceListCode,
)

_LIST_NAMES = {
    SchemeReferenceListCode.QUOTE_TYPE: "QuoteType",
    SchemeReferenceListCode.QUOTE_GROUP: "QuoteGroup",
    SchemeReferenceListCode.QUOTE_NUMBER: "QuoteNumber",
    SchemeReferenceListCode.INTERMEDIARY: "Intermediary",
    SchemeReferenceListCode.BRANCH: "Branch",
    SchemeReferenceListCode.COMMISSION_SCALE: "CommissionScale",
    SchemeReferenceListCode.PREMIUM_FREQUENCY: "PremiumFrequency",
    SchemeReferenceListCode.FEE_STRUCTURE: "FeeStructure",
    SchemeReferenceListCode.PRIMARY_INDUSTRY: "PrimaryIndustry",
    SchemeReferenceListCode.REGION: "Region",
    SchemeReferenceListCode.SALARY_DEFINITION: "SalaryDefinition",
}
_FINGERPRINT = re.compile(r"^[0-9a-f]{64}$")
_MAX_QUOTES = 6


class SchemeReferenceUnavailable(Exception):
    pass


class SchemeReferenceImportRejected(Exception):
    pass


def resolve_reference_database_path() -> Path:
    configured = os.environ.get("TENDERTOOL_REFERENCE_DB")
    if configured:
        return Path(configured).expanduser().resolve()
    local_app_data = os.environ.get("LOCALAPPDATA")
    base = Path(local_app_data) if local_app_data else Path.home() / ".local" / "share"
    return (base / "TenderTool" / "reference-data.db").resolve()


class SchemeReferenceStore:
    def __init__(self, database_path: str | Path | None = None) -> None:
        self.database_path = (
            Path(database_path).expanduser().resolve()
            if database_path is not None
            else resolve_reference_database_path()
        )

    @contextmanager
    def _connection(self) -> Iterator[sqlite3.Connection]:
        if not self.database_path.is_file():
            raise SchemeReferenceUnavailable(
                "Scheme reference data is not initialized."
            )
        try:
            connection = sqlite3.connect(self.database_path, timeout=5)
        except sqlite3.Error as exc:
            raise SchemeReferenceUnavailable(
                "Scheme reference data is unavailable."
            ) from exc
        connection.row_factory = sqlite3.Row
        try:
            yield connection
        except sqlite3.Error as exc:
            connection.rollback()
            raise SchemeReferenceUnavailable(
                "Scheme reference data is unavailable."
            ) from exc
        finally:
            connection.close()

    def get_options(self) -> dict[str, Any]:
        with self._connection() as connection:
            options = connection.execute(
                """
                SELECT Id, List, Value, DisplayOrder, IsActive, ConcurrencyToken
                FROM ReferenceOptions
                WHERE IsActive = 1
                ORDER BY List, DisplayOrder, NormalizedValue, Id
                """
            ).fetchall()
            settings = connection.execute(
                """
                SELECT EffectiveDataMinimumDate, CalculationMinimumDate,
                       CommencementMinimumDate
                FROM ReferenceDataSettings
                WHERE Id = 1
                """
            ).fetchone()
            version = connection.execute(
                """
                SELECT Version, PublishedAt, PublishedBy, ChangeReason
                FROM ReferenceDataVersions
                ORDER BY Version DESC, Id DESC
                LIMIT 1
                """
            ).fetchone()
        if settings is None:
            raise SchemeReferenceUnavailable(
                "Scheme reference settings have not been initialized."
            )
        if version is None:
            raise SchemeReferenceUnavailable(
                "No published Scheme reference-data version is available."
            )

        grouped: dict[str, list[dict[str, Any]]] = {}
        quote_numbers: set[int] = set()
        for row in options:
            list_name = row["List"]
            if list_name == "QuoteNumber":
                try:
                    number = int(row["Value"])
                except (TypeError, ValueError):
                    continue
                if 1 <= number <= _MAX_QUOTES:
                    quote_numbers.add(number)
                continue
            grouped.setdefault(list_name, []).append(
                {
                    "id": row["Id"],
                    "list": list_name,
                    "value": row["Value"],
                    "display_order": row["DisplayOrder"],
                    "is_active": bool(row["IsActive"]),
                    "concurrency_token": row["ConcurrencyToken"],
                }
            )

        return {
            "quote_types": grouped.get("QuoteType", []),
            "quote_groups": grouped.get("QuoteGroup", []),
            "quote_numbers": sorted(quote_numbers),
            "intermediaries": grouped.get("Intermediary", []),
            "branches": grouped.get("Branch", []),
            "commission_scales": grouped.get("CommissionScale", []),
            "premium_frequencies": grouped.get("PremiumFrequency", []),
            "fee_structures": grouped.get("FeeStructure", []),
            "industries": grouped.get("PrimaryIndustry", []),
            "regions": grouped.get("Region", []),
            "salary_definitions": grouped.get("SalaryDefinition", []),
            "effective_data_minimum_date": settings["EffectiveDataMinimumDate"],
            "calculation_minimum_date": settings["CalculationMinimumDate"],
            "commencement_minimum_date": settings["CommencementMinimumDate"],
            "version": {
                "version": version["Version"],
                "published_at": version["PublishedAt"],
                "published_by": version["PublishedBy"],
                "change_reason": version["ChangeReason"],
            },
        }

    def get_assignments(self, role: str, quote_type: str) -> list[str]:
        normalized_role = role.strip().upper()
        normalized_quote_type = quote_type.strip().upper()
        with self._connection() as connection:
            rows = connection.execute(
                """
                SELECT Name
                FROM DoerCheckerAssignments
                WHERE IsActive = 1
                  AND NormalizedRole = ?
                  AND NormalizedQuoteType = ?
                ORDER BY DisplayOrder, NormalizedName, Id
                """,
                (normalized_role, normalized_quote_type),
            ).fetchall()
        return [row["Name"] for row in rows]

    def get_secondary_industries(self, primary_industry: str) -> list[str]:
        with self._connection() as connection:
            rows = connection.execute(
                """
                SELECT secondary.Value
                FROM SecondaryIndustries AS secondary
                JOIN ReferenceOptions AS industry
                  ON industry.Id = secondary.PrimaryIndustryId
                WHERE secondary.IsActive = 1
                  AND industry.IsActive = 1
                  AND industry.NormalizedValue = ?
                ORDER BY secondary.DisplayOrder,
                         secondary.NormalizedValue, secondary.Id
                """,
                (primary_industry.strip().upper(),),
            ).fetchall()
        return [row["Value"] for row in rows]

    def get_commission_bands(
        self, commission_scale: str, intermediary: str
    ) -> list[dict[str, Any]]:
        normalized_scale = commission_scale.strip().upper()
        normalized_intermediary = (
            "*"
            if normalized_scale == "NO COMMISSION"
            else intermediary.strip().upper()
        )
        with self._connection() as connection:
            rows = connection.execute(
                """
                SELECT Id, CommissionScale, Intermediary, BandNumber,
                       Rate, Threshold, IsActive, ConcurrencyToken
                FROM CommissionBands
                WHERE IsActive = 1
                  AND NormalizedCommissionScale = ?
                  AND NormalizedIntermediary = ?
                ORDER BY BandNumber, Id
                """,
                (normalized_scale, normalized_intermediary),
            ).fetchall()
        return [
            {
                "id": row["Id"],
                "commission_scale": row["CommissionScale"],
                "intermediary": row["Intermediary"],
                "band_number": row["BandNumber"],
                "rate": row["Rate"],
                "threshold": row["Threshold"],
                "is_active": bool(row["IsActive"]),
                "concurrency_token": row["ConcurrencyToken"],
            }
            for row in rows
        ]

    def import_snapshot(
        self, request: SchemeReferenceImportRequest
    ) -> dict[str, Any]:
        if not _FINGERPRINT.fullmatch(request.source_checksum):
            raise SchemeReferenceImportRejected(
                "The source checksum must be a lowercase SHA-256 hex digest."
            )
        if (
            not request.actor_id.strip()
            or request.actor_id != request.actor_id.strip()
            or not request.change_reason.strip()
            or request.change_reason != request.change_reason.strip()
        ):
            raise SchemeReferenceImportRejected(
                "Actor and change reason must be trimmed and non-empty."
            )

        with self._connection() as connection:
            try:
                connection.execute("BEGIN IMMEDIATE")
                published = connection.execute(
                    """
                    SELECT Version, SourceChecksum
                    FROM ReferenceDataVersions
                    ORDER BY Version DESC, Id DESC
                    LIMIT 1
                    """
                ).fetchone()
                if published is not None:
                    if published["SourceChecksum"] == request.source_checksum:
                        connection.rollback()
                        return {
                            "outcome": "AlreadyPublished",
                            "version": published["Version"],
                            "source_checksum": request.source_checksum,
                        }
                    raise SchemeReferenceImportRejected(
                        "Reference data is already published from a different source."
                    )

                row_count = 0
                for table in (
                    "ReferenceOptions",
                    "DoerCheckerAssignments",
                    "SecondaryIndustries",
                    "CommissionBands",
                ):
                    row_count += connection.execute(
                        f"SELECT COUNT(*) FROM {table}"
                    ).fetchone()[0]
                if row_count:
                    raise SchemeReferenceImportRejected(
                        "Reference-data rows exist without a published version."
                    )

                self._write_snapshot(connection, request)
                connection.commit()
            except SchemeReferenceImportRejected:
                connection.rollback()
                raise
            except sqlite3.IntegrityError as exc:
                connection.rollback()
                raise SchemeReferenceImportRejected(
                    "The reference snapshot conflicts with existing data."
                ) from exc
        return {
            "outcome": "Published",
            "version": 1,
            "source_checksum": request.source_checksum,
        }

    @staticmethod
    def _write_snapshot(
        connection: sqlite3.Connection, request: SchemeReferenceImportRequest
    ) -> None:
        snapshot = request.snapshot
        now = datetime.now(UTC).isoformat(timespec="microseconds")
        connection.execute(
            """
            INSERT INTO ReferenceDataSettings
                (Id, EffectiveDataMinimumDate, CalculationMinimumDate,
                 CommencementMinimumDate, ModifiedAt, ModifiedBy,
                 ConcurrencyToken)
            VALUES (1, ?, ?, ?, ?, ?, ?)
            ON CONFLICT(Id) DO UPDATE SET
                EffectiveDataMinimumDate = excluded.EffectiveDataMinimumDate,
                CalculationMinimumDate = excluded.CalculationMinimumDate,
                CommencementMinimumDate = excluded.CommencementMinimumDate,
                ModifiedAt = excluded.ModifiedAt,
                ModifiedBy = excluded.ModifiedBy,
                ConcurrencyToken = excluded.ConcurrencyToken
            """,
            (
                snapshot.effective_data_minimum_date.isoformat(),
                snapshot.calculation_minimum_date.isoformat(),
                snapshot.commencement_minimum_date.isoformat(),
                now,
                request.actor_id,
                uuid.uuid4().hex,
            ),
        )

        primary_industries: dict[str, str] = {}
        for option in snapshot.options:
            option_id = str(uuid.uuid4())
            list_name = _LIST_NAMES[option.list]
            connection.execute(
                """
                INSERT INTO ReferenceOptions
                    (Id, List, Value, NormalizedValue, DisplayOrder, IsActive,
                     CreatedAt, CreatedBy, ModifiedAt, ModifiedBy, ConcurrencyToken)
                VALUES (?, ?, ?, ?, ?, 1, ?, ?, ?, ?, ?)
                """,
                (
                    option_id,
                    list_name,
                    option.value,
                    option.normalized_value,
                    option.display_order,
                    now,
                    request.actor_id,
                    now,
                    request.actor_id,
                    uuid.uuid4().hex,
                ),
            )
            if option.list == SchemeReferenceListCode.PRIMARY_INDUSTRY:
                if option.normalized_value in primary_industries:
                    raise SchemeReferenceImportRejected(
                        "The reference snapshot contains duplicate primary industries."
                    )
                primary_industries[option.normalized_value] = option_id

        for assignment in snapshot.doer_checker_assignments:
            connection.execute(
                """
                INSERT INTO DoerCheckerAssignments
                    (Id, Role, NormalizedRole, QuoteType, NormalizedQuoteType,
                     Name, NormalizedName, DisplayOrder, IsActive, CreatedAt,
                     CreatedBy, ModifiedAt, ModifiedBy, ConcurrencyToken)
                VALUES (?, ?, ?, ?, ?, ?, ?, ?, 1, ?, ?, ?, ?, ?)
                """,
                (
                    str(uuid.uuid4()),
                    assignment.role,
                    assignment.normalized_role,
                    assignment.quote_type,
                    assignment.normalized_quote_type,
                    assignment.name,
                    assignment.normalized_name,
                    assignment.display_order,
                    now,
                    request.actor_id,
                    now,
                    request.actor_id,
                    uuid.uuid4().hex,
                ),
            )

        for secondary in snapshot.secondary_industries:
            primary_id = primary_industries.get(
                secondary.normalized_primary_industry
            )
            if primary_id is None:
                raise SchemeReferenceImportRejected(
                    "A secondary industry references an unknown primary industry."
                )
            connection.execute(
                """
                INSERT INTO SecondaryIndustries
                    (Id, PrimaryIndustryId, Value, NormalizedValue,
                     DisplayOrder, IsActive, CreatedAt, CreatedBy,
                     ModifiedAt, ModifiedBy, ConcurrencyToken)
                VALUES (?, ?, ?, ?, ?, 1, ?, ?, ?, ?, ?)
                """,
                (
                    str(uuid.uuid4()),
                    primary_id,
                    secondary.value,
                    secondary.normalized_value,
                    secondary.display_order,
                    now,
                    request.actor_id,
                    now,
                    request.actor_id,
                    uuid.uuid4().hex,
                ),
            )

        for band in snapshot.commission_bands:
            connection.execute(
                """
                INSERT INTO CommissionBands
                    (Id, CommissionScale, NormalizedCommissionScale,
                     Intermediary, NormalizedIntermediary, BandNumber, Rate,
                     Threshold, IsActive, CreatedAt, CreatedBy, ModifiedAt,
                     ModifiedBy, ConcurrencyToken)
                VALUES (?, ?, ?, ?, ?, ?, ?, ?, 1, ?, ?, ?, ?, ?)
                """,
                (
                    str(uuid.uuid4()),
                    band.commission_scale,
                    band.normalized_commission_scale,
                    band.intermediary,
                    band.normalized_intermediary,
                    band.band_number,
                    str(band.rate),
                    str(band.threshold) if band.threshold is not None else None,
                    now,
                    request.actor_id,
                    now,
                    request.actor_id,
                    uuid.uuid4().hex,
                ),
            )

        connection.execute(
            """
            INSERT INTO ReferenceDataVersions
                (Version, PublishedAt, PublishedBy, ChangeReason, SourceType,
                 SourceName, SourceChecksum, SourceSchemaVersion)
            VALUES (1, ?, ?, ?, ?, ?, ?, ?)
            """,
            (
                now,
                request.actor_id,
                request.change_reason,
                snapshot.source_type,
                snapshot.source_name,
                request.source_checksum,
                snapshot.source_schema_version,
            ),
        )
        after_json = json.dumps(
            {
                "SourceType": snapshot.source_type,
                "SourceName": snapshot.source_name,
                "SourceSchemaVersion": snapshot.source_schema_version,
                "SourceChecksum": request.source_checksum,
                "OptionCount": len(snapshot.options),
                "DoerCheckerCount": len(snapshot.doer_checker_assignments),
                "SecondaryIndustryCount": len(snapshot.secondary_industries),
                "CommissionBandCount": len(snapshot.commission_bands),
            },
            separators=(",", ":"),
        )
        connection.execute(
            """
            INSERT INTO ReferenceDataAudits
                (EntityType, EntityId, Operation, BeforeJson, AfterJson,
                 ActorId, ChangeReason, OccurredAt)
            VALUES ('ReferenceDataVersion', '1', 'Import', NULL, ?, ?, ?, ?)
            """,
            (after_json, request.actor_id, request.change_reason, now),
        )
