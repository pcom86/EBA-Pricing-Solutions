from __future__ import annotations

import hashlib
import json
import uuid

import pyodbc
import pytest

from .conftest import locator_hash

pytestmark = pytest.mark.integration


def _run_quote(cur, seeded, *, slot=1, attempt=1, quote_version_id=None, status="QUEUED"):
    run_quote_id = str(uuid.uuid4())
    cur.execute(
        "INSERT INTO pricing.run_quote "
        "(run_quote_id, run_id, quote_version_id, batch_slot, attempt_number, status_code) "
        "VALUES (?, ?, ?, ?, ?, ?)",
        run_quote_id,
        seeded["run"],
        quote_version_id or seeded["quote_version"],
        slot,
        attempt,
        status,
    )
    return run_quote_id


def _assert_integrity_error(cur, sql, *params):
    cur.execute("SAVE TRANSACTION expected_failure")
    with pytest.raises(pyodbc.IntegrityError):
        cur.execute(sql, *params)
    cur.execute("ROLLBACK TRANSACTION expected_failure")


def test_schema_catalog_contract(cur):
    tables = cur.execute(
        "SELECT COUNT(*) FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id "
        "WHERE s.name=N'pricing'"
    ).fetchval()
    assert tables == 30
    assert cur.execute(
        "SELECT COUNT(*) FROM sys.foreign_keys fk JOIN sys.tables t ON t.object_id=fk.parent_object_id "
        "JOIN sys.schemas s ON s.schema_id=t.schema_id "
        "WHERE s.name=N'pricing' AND (fk.is_disabled=1 OR fk.is_not_trusted=1)"
    ).fetchval() == 0
    assert cur.execute(
        "SELECT COUNT(*) FROM sys.check_constraints cc JOIN sys.tables t ON t.object_id=cc.parent_object_id "
        "JOIN sys.schemas s ON s.schema_id=t.schema_id "
        "WHERE s.name=N'pricing' AND (cc.is_disabled=1 OR cc.is_not_trusted=1)"
    ).fetchval() == 0


def test_six_quote_batch_succeeds(cur, seeded):
    # One quote version cannot occupy multiple slots at the same attempt, so create six versions.
    for version in range(2, 7):
        qv = str(uuid.uuid4())
        cur.execute(
            "INSERT INTO pricing.quote_version "
            "(quote_version_id, quote_id, version_number, calculation_date, quote_context_code, "
            "status_code, config_schema_version, config_hash, created_by) "
            "VALUES (?, ?, ?, CAST(GETUTCDATE() AS date), 'TECHNICAL', 'VALIDATED', '1.0', ?, ?)",
            qv, seeded["quote"], version, f"{version:064x}", seeded["staff"],
        )
    versions = [row[0] for row in cur.execute(
        "SELECT quote_version_id FROM pricing.quote_version WHERE quote_id=? ORDER BY version_number",
        seeded["quote"],
    ).fetchall()]
    for slot, quote_version_id in enumerate(versions, start=1):
        _run_quote(cur, seeded, slot=slot, quote_version_id=quote_version_id)
    assert cur.execute(
        "SELECT COUNT(*) FROM pricing.run_quote WHERE run_id=?", seeded["run"]
    ).fetchval() == 6


@pytest.mark.parametrize("slot", [0, 7])
def test_batch_slot_outside_one_to_six_is_rejected(cur, seeded, slot):
    _assert_integrity_error(
        cur,
        "INSERT INTO pricing.run_quote "
        "(run_quote_id, run_id, quote_version_id, batch_slot, attempt_number, status_code) "
        "VALUES (?, ?, ?, ?, 1, 'QUEUED')",
        str(uuid.uuid4()), seeded["run"], seeded["quote_version"], slot,
    )


def test_duplicate_batch_slot_is_rejected(cur, seeded):
    _run_quote(cur, seeded, slot=1)
    second_version = str(uuid.uuid4())
    cur.execute(
        "INSERT INTO pricing.quote_version "
        "(quote_version_id, quote_id, version_number, calculation_date, quote_context_code, "
        "status_code, config_schema_version, config_hash) "
        "VALUES (?, ?, 2, CAST(GETUTCDATE() AS date), 'TECHNICAL', 'VALIDATED', '1.0', ?)",
        second_version, seeded["quote"], "2" * 64,
    )
    _assert_integrity_error(
        cur,
        "INSERT INTO pricing.run_quote "
        "(run_quote_id, run_id, quote_version_id, batch_slot, attempt_number, status_code) "
        "VALUES (?, ?, ?, 1, 1, 'QUEUED')",
        str(uuid.uuid4()), seeded["run"], second_version,
    )


def test_quote_version_number_is_unique_per_quote(cur, seeded):
    _assert_integrity_error(
        cur,
        "INSERT INTO pricing.quote_version "
        "(quote_version_id, quote_id, version_number, calculation_date, quote_context_code, "
        "status_code, config_schema_version, config_hash) "
        "VALUES (?, ?, 1, CAST(GETUTCDATE() AS date), 'TECHNICAL', 'VALIDATED', '1.0', ?)",
        str(uuid.uuid4()), seeded["quote"], "3" * 64,
    )


def test_malformed_json_is_rejected(cur, seeded):
    product_family_id = cur.execute(
        "INSERT INTO pricing.product_family (code, display_name) OUTPUT INSERTED.product_family_id "
        "VALUES (?, ?)", f"F-{uuid.uuid4().hex[:20]}", "Family"
    ).fetchval()
    product_id = cur.execute(
        "INSERT INTO pricing.product (code, display_name, product_family_id, engine_product_code) "
        "OUTPUT INSERTED.product_id VALUES (?, ?, ?, ?)",
        f"P-{uuid.uuid4().hex[:20]}", "Product", product_family_id, f"E-{uuid.uuid4().hex[:32]}",
    ).fetchval()
    _assert_integrity_error(
        cur,
        "INSERT INTO pricing.quote_product "
        "(quote_product_id, quote_version_id, product_id, config_json, config_schema_version, config_hash) "
        "VALUES (?, ?, ?, ?, '1.0', ?)",
        str(uuid.uuid4()), seeded["quote_version"], product_id, "{not-json", "4" * 64,
    )


def test_invalid_sha256_is_rejected(cur, seeded):
    _assert_integrity_error(
        cur,
        "INSERT INTO pricing.stored_object "
        "(object_id,bucket,object_key,version_id,object_locator_hash,zone,object_type_code,size_bytes,sha256) "
        "VALUES (?,?,?,?,?,'INPUT','CTR',1,?)",
        str(uuid.uuid4()), "bucket", "key", "v1", b"x" * 32, "not-a-sha256",
    )


def test_duplicate_object_locator_hash_is_rejected(cur, seeded):
    digest = locator_hash("bucket", "same/key", "v1")
    cur.execute(
        "INSERT INTO pricing.stored_object "
        "(object_id,bucket,object_key,version_id,object_locator_hash,zone,object_type_code,size_bytes,sha256) "
        "VALUES (?,?,?,?,?,'INPUT','CTR',1,?)",
        str(uuid.uuid4()), "bucket", "same/key", "v1", digest, "5" * 64,
    )
    _assert_integrity_error(
        cur,
        "INSERT INTO pricing.stored_object "
        "(object_id,bucket,object_key,version_id,object_locator_hash,zone,object_type_code,size_bytes,sha256) "
        "VALUES (?,?,?,?,?,'INPUT','CTR',1,?)",
        str(uuid.uuid4()), "another-bucket", "different/key", "v2", digest, "6" * 64,
    )


def test_locator_hash_is_deterministic_and_unambiguous():
    first = locator_hash("ab", "c", "v1")
    assert first == locator_hash("ab", "c", "v1")
    assert first != locator_hash("a", "bc", "v1")
    canonical = json.dumps(["ab", "c", "v1"], ensure_ascii=False, separators=(",", ":")).encode()
    assert first == hashlib.sha256(canonical).digest()


def test_orphan_run_quote_is_rejected(cur, seeded):
    _assert_integrity_error(
        cur,
        "INSERT INTO pricing.run_quote "
        "(run_quote_id,run_id,quote_version_id,batch_slot,attempt_number,status_code) "
        "VALUES (?,?,?,?,1,'QUEUED')",
        str(uuid.uuid4()), str(uuid.uuid4()), seeded["quote_version"], 1,
    )


def test_status_event_sequence_is_unique(cur, seeded):
    run_quote = _run_quote(cur, seeded)
    cur.execute(
        "INSERT INTO pricing.run_status_event "
        "(run_id,run_quote_id,status_code,sequence_number) VALUES (?,?, 'QUEUED', 1)",
        seeded["run"], run_quote,
    )
    _assert_integrity_error(
        cur,
        "INSERT INTO pricing.run_status_event "
        "(run_id,run_quote_id,status_code,sequence_number) VALUES (?,?, 'VALIDATING', 1)",
        seeded["run"], run_quote,
    )


def test_retry_same_quote_version_with_higher_attempt_succeeds(cur, seeded):
    first = _run_quote(cur, seeded, slot=1, attempt=1)
    # A retry is a new run because batch_slot is unique inside a run.
    retry_run = str(uuid.uuid4())
    cur.execute(
        "INSERT INTO pricing.run "
        "(run_id,engine_version_id,basis_version_id,assumption_version_id,correlation_id,status_code) "
        "VALUES (?,?,?,?,?,'QUEUED')",
        retry_run, seeded["engine_version"], seeded["basis_version"],
        seeded["assumption_version"], str(uuid.uuid4()),
    )
    second = str(uuid.uuid4())
    cur.execute(
        "INSERT INTO pricing.run_quote "
        "(run_quote_id,run_id,quote_version_id,batch_slot,attempt_number,status_code) "
        "VALUES (?,?,?,1,2,'QUEUED')",
        second, retry_run, seeded["quote_version"],
    )
    assert first != second


def test_successful_and_failed_quotes_can_coexist(cur, seeded):
    first = _run_quote(cur, seeded, slot=1, status="COMPLETED")
    second_version = str(uuid.uuid4())
    cur.execute(
        "INSERT INTO pricing.quote_version "
        "(quote_version_id,quote_id,version_number,calculation_date,quote_context_code,status_code,config_schema_version,config_hash) "
        "VALUES (?,?,2,CAST(GETUTCDATE() AS date),'TECHNICAL','VALIDATED','1.0',?)",
        second_version, seeded["quote"], "7" * 64,
    )
    second = _run_quote(cur, seeded, slot=2, quote_version_id=second_version, status="FAILED")
    rows = cur.execute(
        "SELECT status_code FROM pricing.run_quote WHERE run_quote_id IN (?,?) ORDER BY status_code",
        first, second,
    ).fetchall()
    assert [row[0] for row in rows] == ["COMPLETED", "FAILED"]


def test_member_and_aggregate_result_grains_coexist(cur, seeded):
    run_quote = _run_quote(cur, seeded)
    family = cur.execute(
        "INSERT INTO pricing.product_family (code,display_name) OUTPUT INSERTED.product_family_id VALUES (?,?)",
        f"F-{uuid.uuid4().hex[:20]}", "Family",
    ).fetchval()
    product = cur.execute(
        "INSERT INTO pricing.product (code,display_name,product_family_id,engine_product_code) "
        "OUTPUT INSERTED.product_id VALUES (?,?,?,?)",
        f"P-{uuid.uuid4().hex[:20]}", "Product", family, f"E-{uuid.uuid4().hex[:32]}",
    ).fetchval()
    quote_product = str(uuid.uuid4())
    cur.execute(
        "INSERT INTO pricing.quote_product "
        "(quote_product_id,quote_version_id,product_id,config_json,config_schema_version,config_hash) "
        "VALUES (?,?,?,'{}','1.0',?)",
        quote_product, seeded["quote_version"], product, "8" * 64,
    )
    category = str(uuid.uuid4())
    cur.execute(
        "INSERT INTO pricing.scheme_category "
        "(scheme_category_id,quote_version_id,category_number,category_name) VALUES (?,?,1,'Main')",
        category, seeded["quote_version"],
    )
    category_config = str(uuid.uuid4())
    cur.execute(
        "INSERT INTO pricing.category_config "
        "(category_config_id,quote_product_id,scheme_category_id,config_json,config_schema_version,config_hash) "
        "VALUES (?,?,?,'{}','1.0',?)",
        category_config, quote_product, category, "9" * 64,
    )
    member = str(uuid.uuid4())
    cur.execute(
        "INSERT INTO pricing.member_identity (member_id,scheme_id,employee_number) VALUES (?,?,?)",
        member, seeded["scheme"], "EMP-1",
    )
    run_member = cur.execute(
        "INSERT INTO pricing.run_member "
        "(run_quote_id,member_id,source_object_id,source_role_code,source_row_index,scheme_category_id) "
        "OUTPUT INSERTED.run_member_id VALUES (?,?,?,'test_fixture',?,?)",
        run_quote, member, seeded["source_object"], 1, category,
    ).fetchval()
    cur.execute(
        "INSERT INTO pricing.member_pricing_result "
        "(run_quote_id,run_member_id,quote_product_id,category_config_id,total_cover,technical_premium) "
        "VALUES (?,?,?,?,1000000.0000,1234.5600)",
        run_quote, run_member, quote_product, category_config,
    )
    cur.execute(
        "INSERT INTO pricing.pricing_result "
        "(run_quote_id,quote_product_id,category_config_id,quote_context_code,number_of_members,total_cover,config_hash) "
        "VALUES (?,?,?,'TECHNICAL',1,1000000.0000,?)",
        run_quote, quote_product, category_config, "9" * 64,
    )
    assert cur.execute(
        "SELECT COUNT(*) FROM pricing.member_pricing_result WHERE run_quote_id=?", run_quote
    ).fetchval() == 1
    assert cur.execute(
        "SELECT COUNT(*) FROM pricing.pricing_result WHERE run_quote_id=?", run_quote
    ).fetchval() == 1


def test_transaction_rollback_leaves_no_partial_rows(db, seeded):
    cur = db.cursor()
    marker = str(uuid.uuid4())
    cur.execute("SAVE TRANSACTION rollback_probe")
    cur.execute(
        "INSERT INTO pricing.case_ (case_id, chorus_quote_number) VALUES (?,?)",
        marker, "ROLLBACK-PROBE",
    )
    assert cur.execute("SELECT COUNT(*) FROM pricing.case_ WHERE case_id=?", marker).fetchval() == 1
    cur.execute("ROLLBACK TRANSACTION rollback_probe")
    assert cur.execute("SELECT COUNT(*) FROM pricing.case_ WHERE case_id=?", marker).fetchval() == 0
