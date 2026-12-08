from __future__ import annotations

import os
import uuid
from contextlib import contextmanager

import pyodbc
import pytest

_DEFAULT_SERVER = r"localhost\SQLEXPRESS"
_DEFAULT_DATABASE = "GapPricingSchemaTest_Mohamed"


def _connection_string(database: str | None = None) -> str:
    configured = os.getenv("GAP_PRICING_TEST_DB_CONNECTION_STRING")
    if configured:
        return configured
    server = os.getenv("GAP_PRICING_TEST_DB_SERVER", _DEFAULT_SERVER)
    db = database or os.getenv("GAP_PRICING_TEST_DB_NAME", _DEFAULT_DATABASE)
    driver = os.getenv("GAP_PRICING_TEST_DB_DRIVER", "ODBC Driver 18 for SQL Server")
    return (
        f"DRIVER={{{driver}}};SERVER={server};DATABASE={db};"
        "Trusted_Connection=yes;Encrypt=no;TrustServerCertificate=yes;"
    )


@pytest.fixture(scope="session")
def db_connection_string() -> str:
    return _connection_string()


@pytest.fixture(scope="session", autouse=True)
def require_test_database(db_connection_string: str) -> None:
    try:
        conn = pyodbc.connect(db_connection_string, timeout=10, autocommit=True)
    except pyodbc.Error as exc:
        pytest.skip(f"SQL Server integration database unavailable: {exc}")
    try:
        row = conn.execute(
            "SELECT DB_NAME(), COUNT(*) FROM sys.tables t "
            "JOIN sys.schemas s ON s.schema_id=t.schema_id WHERE s.name=N'pricing'"
        ).fetchone()
        if row[0] != _DEFAULT_DATABASE and not os.getenv("GAP_PRICING_ALLOW_ANY_TEST_DB"):
            pytest.fail(
                f"Safety stop: connected to {row[0]!r}, expected {_DEFAULT_DATABASE!r}. "
                "Set GAP_PRICING_ALLOW_ANY_TEST_DB=1 only for another disposable DB."
            )
        if row[1] != 30:
            pytest.fail(f"Expected 30 pricing tables, found {row[1]} in {row[0]}")
    finally:
        conn.close()


@pytest.fixture
def db(db_connection_string: str):
    conn = pyodbc.connect(db_connection_string, timeout=10, autocommit=False)
    try:
        yield conn
    finally:
        conn.rollback()
        conn.close()


@pytest.fixture
def cur(db):
    return db.cursor()


@pytest.fixture
def ids() -> dict[str, str]:
    names = [
        "staff", "case", "scheme", "quote", "quote_version", "product_family",
        "engine_version", "basis_object", "assumption_object", "basis_version",
        "assumption_version", "run", "correlation", "source_object",
    ]
    return {name: str(uuid.uuid4()) for name in names}


def locator_hash(bucket: str, object_key: str, version_id: str) -> bytes:
    import hashlib
    import json

    canonical = json.dumps(
        [bucket, object_key, version_id],
        ensure_ascii=False,
        separators=(",", ":"),
    ).encode("utf-8")
    return hashlib.sha256(canonical).digest()


@pytest.fixture
def seeded(cur, ids):
    cur.execute(
        "INSERT INTO pricing.staff (staff_id, full_name, email) VALUES (?, ?, ?)",
        ids["staff"], "Schema Test User", f"schema-test-{ids['staff']}@example.invalid",
    )
    cur.execute(
        "INSERT INTO pricing.case_ (case_id, chorus_quote_number, created_by) VALUES (?, ?, ?)",
        ids["case"], "TEST-CASE", ids["staff"],
    )
    cur.execute(
        "INSERT INTO pricing.scheme "
        "(scheme_id, case_id, scheme_business_key, scheme_name, created_by) "
        "VALUES (?, ?, ?, ?, ?)",
        ids["scheme"], ids["case"], f"TEST-{ids['scheme']}", "Test Scheme", ids["staff"],
    )
    cur.execute(
        "INSERT INTO pricing.quote "
        "(quote_id, scheme_id, quote_sequence, quote_type_code, quote_group_code, created_by) "
        "VALUES (?, ?, 1, 'QUOTE', 'CORE', ?)",
        ids["quote"], ids["scheme"], ids["staff"],
    )
    cur.execute(
        "INSERT INTO pricing.quote_version "
        "(quote_version_id, quote_id, version_number, calculation_date, quote_context_code, "
        "status_code, config_schema_version, config_hash, created_by) "
        "VALUES (?, ?, 1, CAST(GETUTCDATE() AS date), 'TECHNICAL', 'VALIDATED', '1.0', ?, ?)",
        ids["quote_version"], ids["quote"], "a" * 64, ids["staff"],
    )
    cur.execute(
        "INSERT INTO pricing.engine_version "
        "(engine_version_id, version_code, git_commit_hash, image_tag) VALUES (?, 'test', ?, ?)",
        ids["engine_version"], "1" * 40, f"test-{ids['engine_version']}",
    )
    for object_name, key in (("basis_object", "basis"), ("assumption_object", "assumption"), ("source_object", "source")):
        bucket = "gap-pricing-test"
        object_key = f"tests/{ids[object_name]}/{key}.json"
        version_id = "v1"
        cur.execute(
            "INSERT INTO pricing.stored_object "
            "(object_id, bucket, object_key, version_id, object_locator_hash, zone, "
            "object_type_code, content_type, size_bytes, sha256, original_name, created_by) "
            "VALUES (?, ?, ?, ?, ?, 'REFERENCE', 'MANIFEST', 'application/json', 2, ?, ?, ?)",
            ids[object_name], bucket, object_key, version_id,
            locator_hash(bucket, object_key, version_id), "b" * 64, f"{key}.json", ids["staff"],
        )
    cur.execute(
        "INSERT INTO pricing.basis_version "
        "(basis_version_id, version_code, manifest_object_id, bundle_hash) VALUES (?, ?, ?, ?)",
        ids["basis_version"], f"basis-{ids['basis_version']}", ids["basis_object"], "c" * 64,
    )
    cur.execute(
        "INSERT INTO pricing.assumption_version "
        "(assumption_version_id, version_code, manifest_object_id, bundle_hash) VALUES (?, ?, ?, ?)",
        ids["assumption_version"], f"assumption-{ids['assumption_version']}", ids["assumption_object"], "d" * 64,
    )
    cur.execute(
        "INSERT INTO pricing.run "
        "(run_id, engine_version_id, basis_version_id, assumption_version_id, correlation_id, "
        "status_code, requested_by) VALUES (?, ?, ?, ?, ?, 'QUEUED', ?)",
        ids["run"], ids["engine_version"], ids["basis_version"],
        ids["assumption_version"], ids["correlation"], ids["staff"],
    )
    return ids


@contextmanager
def savepoint(cur, name: str):
    cur.execute(f"SAVE TRANSACTION {name}")
    try:
        yield
    except Exception:
        cur.execute(f"ROLLBACK TRANSACTION {name}")
        raise
