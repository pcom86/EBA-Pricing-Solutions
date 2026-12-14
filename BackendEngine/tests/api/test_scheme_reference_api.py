from __future__ import annotations

import sqlite3
import uuid

import pytest
from fastapi.testclient import TestClient
from pricing_api import create_app

pytestmark = pytest.mark.unit


def create_database(path, *, published: bool) -> None:
    with sqlite3.connect(path) as connection:
        connection.executescript(
            """
            CREATE TABLE ReferenceOptions (
                Id TEXT PRIMARY KEY, List TEXT NOT NULL, Value TEXT NOT NULL,
                NormalizedValue TEXT NOT NULL, DisplayOrder INTEGER NOT NULL,
                IsActive INTEGER NOT NULL, CreatedAt TEXT NOT NULL,
                CreatedBy TEXT NOT NULL, ModifiedAt TEXT NOT NULL,
                ModifiedBy TEXT NOT NULL, ConcurrencyToken TEXT NOT NULL
            );
            CREATE TABLE ReferenceDataSettings (
                Id INTEGER PRIMARY KEY, EffectiveDataMinimumDate TEXT NOT NULL,
                CalculationMinimumDate TEXT NOT NULL,
                CommencementMinimumDate TEXT NOT NULL, ModifiedAt TEXT NOT NULL,
                ModifiedBy TEXT NOT NULL, ConcurrencyToken TEXT NOT NULL
            );
            CREATE TABLE ReferenceDataVersions (
                Id INTEGER PRIMARY KEY AUTOINCREMENT, Version INTEGER NOT NULL,
                PublishedAt TEXT NOT NULL, PublishedBy TEXT NOT NULL,
                ChangeReason TEXT, SourceType TEXT, SourceName TEXT,
                SourceChecksum TEXT, SourceSchemaVersion INTEGER
            );
            CREATE TABLE DoerCheckerAssignments (
                Id TEXT PRIMARY KEY, Role TEXT NOT NULL, NormalizedRole TEXT NOT NULL,
                QuoteType TEXT NOT NULL, NormalizedQuoteType TEXT NOT NULL,
                Name TEXT NOT NULL, NormalizedName TEXT NOT NULL,
                DisplayOrder INTEGER NOT NULL, IsActive INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL, CreatedBy TEXT NOT NULL,
                ModifiedAt TEXT NOT NULL, ModifiedBy TEXT NOT NULL,
                ConcurrencyToken TEXT NOT NULL
            );
            CREATE TABLE SecondaryIndustries (
                Id TEXT PRIMARY KEY, PrimaryIndustryId TEXT NOT NULL,
                Value TEXT NOT NULL, NormalizedValue TEXT NOT NULL,
                DisplayOrder INTEGER NOT NULL, IsActive INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL, CreatedBy TEXT NOT NULL,
                ModifiedAt TEXT NOT NULL, ModifiedBy TEXT NOT NULL,
                ConcurrencyToken TEXT NOT NULL
            );
            CREATE TABLE CommissionBands (
                Id TEXT PRIMARY KEY, CommissionScale TEXT NOT NULL,
                NormalizedCommissionScale TEXT NOT NULL,
                Intermediary TEXT NOT NULL, NormalizedIntermediary TEXT NOT NULL,
                BandNumber INTEGER NOT NULL, Rate NUMERIC NOT NULL,
                Threshold NUMERIC, IsActive INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL, CreatedBy TEXT NOT NULL,
                ModifiedAt TEXT NOT NULL, ModifiedBy TEXT NOT NULL,
                ConcurrencyToken TEXT NOT NULL
            );
            CREATE TABLE ReferenceDataAudits (
                Id INTEGER PRIMARY KEY AUTOINCREMENT, EntityType TEXT NOT NULL,
                EntityId TEXT NOT NULL, Operation TEXT NOT NULL, BeforeJson TEXT,
                AfterJson TEXT, ActorId TEXT NOT NULL, ChangeReason TEXT NOT NULL,
                OccurredAt TEXT NOT NULL
            );
            """
        )
        if not published:
            return
        now = "2026-01-02T03:04:05+00:00"
        primary_id = str(uuid.uuid4())
        option_rows = [
            (primary_id, "PrimaryIndustry", "Industry A", "INDUSTRY A", 1, 1),
            (str(uuid.uuid4()), "QuoteType", "Plan", "PLAN", 1, 1),
            (str(uuid.uuid4()), "QuoteNumber", "1", "1", 1, 1),
            (str(uuid.uuid4()), "QuoteNumber", "99", "99", 2, 1),
        ]
        connection.executemany(
            """
            INSERT INTO ReferenceOptions
                (Id, List, Value, NormalizedValue, DisplayOrder, IsActive,
                 CreatedAt, CreatedBy, ModifiedAt, ModifiedBy, ConcurrencyToken)
            VALUES (?, ?, ?, ?, ?, ?, ?, 'test', ?, 'test', 'token')
            """,
            [(*row, now, now) for row in option_rows],
        )
        connection.execute(
            """
            INSERT INTO ReferenceDataSettings
                VALUES (1, '2022-01-01', '2022-02-01', '2022-03-01',
                        ?, 'test', 'token')
            """,
            (now,),
        )
        connection.execute(
            """
            INSERT INTO ReferenceDataVersions
                (Version, PublishedAt, PublishedBy, ChangeReason, SourceType,
                 SourceName, SourceChecksum, SourceSchemaVersion)
            VALUES (1, ?, 'test', 'seed', 'LegacyParquet', 'seed.xlsx',
                    ?, 1)
            """,
            (now, "a" * 64),
        )
        connection.execute(
            """
            INSERT INTO DoerCheckerAssignments
                VALUES (?, 'DOER', 'DOER', 'Plan', 'PLAN', 'Alice', 'ALICE',
                        1, 1, ?, 'test', ?, 'test', 'token')
            """,
            (str(uuid.uuid4()), now, now),
        )
        connection.execute(
            """
            INSERT INTO SecondaryIndustries
                VALUES (?, ?, 'Secondary A', 'SECONDARY A', 1, 1,
                        ?, 'test', ?, 'test', 'token')
            """,
            (str(uuid.uuid4()), primary_id, now, now),
        )
        connection.execute(
            """
            INSERT INTO CommissionBands
                VALUES (?, 'Standard', 'STANDARD', 'Broker A', 'BROKER A',
                        1, 0.125, 1000, 1, ?, 'test', ?, 'test', 'token')
            """,
            (str(uuid.uuid4()), now, now),
        )


def test_scheme_reference_reads_preserve_filters_and_order(tmp_path):
    database_path = tmp_path / "references.sqlite3"
    create_database(database_path, published=True)
    with TestClient(
        create_app(
            autosave_database_path=tmp_path / "autosaves.sqlite3",
            reference_database_path=database_path,
        ),
        client=("127.0.0.1", 50000),
    ) as client:
        options = client.get("/api/v1/scheme-reference/options")
        assert options.status_code == 200
        body = options.json()
        assert [item["value"] for item in body["quote_types"]] == ["Plan"]
        assert body["quote_numbers"] == [1]
        assert body["effective_data_minimum_date"] == "2022-01-01"
        assert body["version"]["version"] == 1

        assert client.get(
            "/api/v1/scheme-reference/assignments",
            params={"role": "DOER", "quote_type": " plan "},
        ).json() == ["Alice"]
        assert client.get(
            "/api/v1/scheme-reference/secondary-industries",
            params={"primary_industry": "industry a"},
        ).json() == ["Secondary A"]
        bands = client.get(
            "/api/v1/scheme-reference/commission-bands",
            params={"commission_scale": "standard", "intermediary": "broker a"},
        ).json()
        assert bands[0]["rate"] == "0.125"
        assert bands[0]["threshold"] == "1000"


def import_payload(*, checksum: str = "b" * 64, primary_name: str = "Industry A"):
    return {
        "snapshot": {
            "sourceType": "LegacyParquet",
            "sourceName": "source.xlsx",
            "sourceSchemaVersion": 1,
            "effectiveDataMinimumDate": "2022-01-01",
            "calculationMinimumDate": "2022-01-01",
            "commencementMinimumDate": "2022-01-01",
            "options": [
                {
                    "list": 0,
                    "value": "Plan",
                    "normalizedValue": "PLAN",
                    "displayOrder": 1,
                },
                {
                    "list": 8,
                    "value": primary_name,
                    "normalizedValue": primary_name.upper(),
                    "displayOrder": 1,
                },
            ],
            "doerCheckerAssignments": [
                {
                    "role": "DOER",
                    "normalizedRole": "DOER",
                    "quoteType": "Plan",
                    "normalizedQuoteType": "PLAN",
                    "name": "Alice",
                    "normalizedName": "ALICE",
                    "displayOrder": 1,
                }
            ],
            "secondaryIndustries": [
                {
                    "primaryIndustry": "Unknown",
                    "normalizedPrimaryIndustry": "UNKNOWN",
                    "value": "Secondary A",
                    "normalizedValue": "SECONDARY A",
                    "displayOrder": 1,
                }
            ],
            "commissionBands": [],
        },
        "sourceChecksum": checksum,
        "actorId": "importer@test",
        "changeReason": "Initial bootstrap",
    }


def test_scheme_reference_import_is_atomic_and_idempotent(tmp_path):
    database_path = tmp_path / "references.sqlite3"
    create_database(database_path, published=False)
    with TestClient(
        create_app(
            autosave_database_path=tmp_path / "autosaves.sqlite3",
            reference_database_path=database_path,
        ),
        client=("127.0.0.1", 50000),
    ) as client:
        rejected = client.post(
            "/api/v1/scheme-reference/import", json=import_payload()
        )
        assert rejected.status_code == 409
        with sqlite3.connect(database_path) as connection:
            assert connection.execute(
                "SELECT COUNT(*) FROM ReferenceOptions"
            ).fetchone()[0] == 0

        payload = import_payload()
        payload["snapshot"]["secondaryIndustries"][0].update(
            primaryIndustry="Industry A", normalizedPrimaryIndustry="INDUSTRY A"
        )
        published = client.post(
            "/api/v1/scheme-reference/import", json=payload
        )
        assert published.status_code == 200
        assert published.json()["outcome"] == "Published"
        assert client.post(
            "/api/v1/scheme-reference/import", json=payload
        ).json()["outcome"] == "AlreadyPublished"

        changed = import_payload(checksum="c" * 64)
        assert client.post(
            "/api/v1/scheme-reference/import", json=changed
        ).status_code == 409
        with sqlite3.connect(database_path) as connection:
            assert connection.execute(
                "SELECT COUNT(*) FROM ReferenceDataAudits"
            ).fetchone()[0] == 1


def test_scheme_reference_import_updates_preinitialized_settings(tmp_path):
    database_path = tmp_path / "references.sqlite3"
    create_database(database_path, published=False)
    with sqlite3.connect(database_path) as connection:
        connection.execute(
            """
            INSERT INTO ReferenceDataSettings
                VALUES (1, '2020-01-01', '2020-01-01', '2020-01-01',
                        '2020-01-01T00:00:00+00:00', 'setup', 'old-token')
            """
        )
    payload = import_payload()
    payload["snapshot"]["secondaryIndustries"][0].update(
        primaryIndustry="Industry A", normalizedPrimaryIndustry="INDUSTRY A"
    )
    with TestClient(
        create_app(
            autosave_database_path=tmp_path / "autosaves.sqlite3",
            reference_database_path=database_path,
        ),
        client=("127.0.0.1", 50000),
    ) as client:
        response = client.post("/api/v1/scheme-reference/import", json=payload)

    assert response.status_code == 200
    with sqlite3.connect(database_path) as connection:
        assert connection.execute(
            "SELECT EffectiveDataMinimumDate FROM ReferenceDataSettings WHERE Id = 1"
        ).fetchone()[0] == "2022-01-01"


def test_scheme_reference_requires_loopback_origin(tmp_path):
    database_path = tmp_path / "references.sqlite3"
    create_database(database_path, published=True)
    with TestClient(
        create_app(
            autosave_database_path=tmp_path / "autosaves.sqlite3",
            reference_database_path=database_path,
        ),
        client=("127.0.0.1", 50000),
    ) as client:
        response = client.get(
            "/api/v1/scheme-reference/options",
            headers={"Origin": "https://example.com"},
        )
    assert response.status_code == 403
    assert response.json()["error"]["code"] == "LOCAL_ONLY"


def test_scheme_reference_reports_missing_database(tmp_path):
    with TestClient(
        create_app(
            autosave_database_path=tmp_path / "autosaves.sqlite3",
            reference_database_path=tmp_path / "missing.sqlite3",
        ),
        client=("127.0.0.1", 50000),
    ) as client:
        response = client.get("/api/v1/scheme-reference/options")
    assert response.status_code == 503
    assert response.json()["error"]["code"] == "REFERENCE_DATA_UNAVAILABLE"
