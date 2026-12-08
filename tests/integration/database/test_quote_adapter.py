from __future__ import annotations

from datetime import date
from uuid import UUID
import uuid

import pytest
import pyodbc

from BackendEngine.pricing_engine.persistence.objects import (
    StoredObject,
    register_stored_object,
)
from BackendEngine.pricing_engine.persistence.quotes import (
    CategoryConfigRecord,
    QuoteProductRecord,
    QuoteVersionRecord,
    add_category_config,
    add_quote_input,
    add_quote_product,
    add_scheme_category,
    create_quote,
    create_quote_version,
    get_or_create_case,
    get_or_create_scheme,
)

pytestmark = pytest.mark.integration


def test_quote_versions_are_immutable_and_independent(
    cur,
    seeded,
):
    suffix = uuid.uuid4().hex[:12]

    # --------------------------------------------------------------
    # Durable business entities are idempotent.
    # --------------------------------------------------------------

    case_id_1 = get_or_create_case(
        cur,
        chorus_quote_number=f"Q-{suffix}",
        tender_number=f"T-{suffix}",
        created_by=seeded["staff"],
    )

    case_id_2 = get_or_create_case(
        cur,
        chorus_quote_number=f"Q-{suffix}",
        tender_number=f"T-{suffix}",
        created_by=seeded["staff"],
    )

    assert UUID(case_id_1) == UUID(case_id_2)

    scheme_id_1 = get_or_create_scheme(
        cur,
        scheme_business_key=f"SCHEME-{suffix}",
        scheme_name="Immutable Quote Test Scheme",
        case_id=case_id_1,
        created_by=seeded["staff"],
    )

    scheme_id_2 = get_or_create_scheme(
        cur,
        scheme_business_key=f"SCHEME-{suffix}",
        scheme_name="Immutable Quote Test Scheme",
        case_id=case_id_1,
        created_by=seeded["staff"],
    )

    assert UUID(scheme_id_1) == UUID(scheme_id_2)

    quote_id = create_quote(
        cur,
        scheme_id=scheme_id_1,
        quote_sequence=1,
        quote_type_code="QUOTE",
        quote_group_code="CORE",
        external_quote_number=f"EXT-{suffix}",
        created_by=seeded["staff"],
    )

    # --------------------------------------------------------------
    # Reference product for both quote versions.
    # --------------------------------------------------------------

    product_family_id = cur.execute(
        """
        INSERT INTO pricing.product_family (
            code,
            display_name
        )
        OUTPUT INSERTED.product_family_id
        VALUES (?, ?)
        """,
        f"F-{suffix}",
        "Test Family",
    ).fetchval()

    product_id = cur.execute(
        """
        INSERT INTO pricing.product (
            code,
            display_name,
            product_family_id,
            engine_product_code
        )
        OUTPUT INSERTED.product_id
        VALUES (?, ?, ?, ?)
        """,
        f"P-{suffix}",
        "Test Product",
        product_family_id,
        f"ENGINE-{suffix}",
    ).fetchval()

    # --------------------------------------------------------------
    # Version 1.
    # --------------------------------------------------------------

    version_1_id = create_quote_version(
        cur,
        QuoteVersionRecord(
            quote_id=quote_id,
            version_number=1,
            calculation_date=date(2026, 11, 17),
            commencement_date=date(2027, 1, 1),
            quote_context_code="TECHNICAL",
            status_code="VALIDATED",
            config_schema_version="1.0",
            config_hash="1" * 64,
            doer_staff_id=seeded["staff"],
            created_by=seeded["staff"],
        ),
    )

    product_1_id = add_quote_product(
        cur,
        QuoteProductRecord(
            quote_version_id=version_1_id,
            product_id=product_id,
            config_json=(
                '{"benefit_multiple":3,'
                '"salary_definition":"total_package"}'
            ),
            config_schema_version="1.0",
            config_hash="2" * 64,
        ),
    )

    category_1_id = add_scheme_category(
        cur,
        quote_version_id=version_1_id,
        category_number=1,
        category_name="Main Members",
        category_flag="1001",
    )

    category_config_1_id = add_category_config(
        cur,
        CategoryConfigRecord(
            quote_product_id=product_1_id,
            scheme_category_id=category_1_id,
            member_type_code="ACTIVE",
            benefit_type_code="CORE",
            config_json='{"benefit_multiple":3}',
            config_schema_version="1.0",
            config_hash="3" * 64,
        ),
    )

    input_object = StoredObject(
        bucket="gap-pricing-test",
        object_key=f"quotes/{version_1_id}/input.json",
        version_id="v1",
        zone="INPUT",
        object_type_code="JSON",
        content_type="application/json",
        size_bytes=50,
        sha256="4" * 64,
        original_name="input.json",
        created_by=seeded["staff"],
    )

    object_id = register_stored_object(
        cur,
        input_object,
    )

    quote_input_id = add_quote_input(
        cur,
        quote_version_id=version_1_id,
        input_number=1,
        input_role_code="PRIMARY",
        input_type_code="JSON",
        input_source_code="WORKBENCH",
        object_id=object_id,
        schema_version="1.0",
    )

    # --------------------------------------------------------------
    # Version 2 has deliberately different configuration.
    # --------------------------------------------------------------

    version_2_id = create_quote_version(
        cur,
        QuoteVersionRecord(
            quote_id=quote_id,
            version_number=2,
            calculation_date=date(2026, 11, 17),
            commencement_date=date(2027, 1, 1),
            quote_context_code="FINAL",
            status_code="VALIDATED",
            config_schema_version="1.1",
            config_hash="5" * 64,
            checker_staff_id=seeded["staff"],
            created_by=seeded["staff"],
        ),
    )

    product_2_id = add_quote_product(
        cur,
        QuoteProductRecord(
            quote_version_id=version_2_id,
            product_id=product_id,
            config_json=(
                '{"benefit_multiple":4,'
                '"salary_definition":"total_package"}'
            ),
            config_schema_version="1.1",
            config_hash="6" * 64,
        ),
    )

    category_2_id = add_scheme_category(
        cur,
        quote_version_id=version_2_id,
        category_number=1,
        category_name="Main Members",
        category_flag="1001",
    )

    category_config_2_id = add_category_config(
        cur,
        CategoryConfigRecord(
            quote_product_id=product_2_id,
            scheme_category_id=category_2_id,
            member_type_code="ACTIVE",
            benefit_type_code="CORE",
            config_json='{"benefit_multiple":4}',
            config_schema_version="1.1",
            config_hash="7" * 64,
        ),
    )

    # --------------------------------------------------------------
    # Prove both versions coexist and own separate children.
    # --------------------------------------------------------------

    versions = cur.execute(
        """
        SELECT
            quote_version_id,
            version_number,
            quote_context_code,
            config_schema_version,
            config_hash
        FROM pricing.quote_version
        WHERE quote_id = ?
        ORDER BY version_number
        """,
        quote_id,
    ).fetchall()

    assert len(versions) == 2

    assert UUID(str(versions[0].quote_version_id)) == UUID(
        version_1_id
    )
    assert versions[0].version_number == 1
    assert versions[0].quote_context_code == "TECHNICAL"
    assert versions[0].config_schema_version == "1.0"
    assert versions[0].config_hash == "1" * 64

    assert UUID(str(versions[1].quote_version_id)) == UUID(
        version_2_id
    )
    assert versions[1].version_number == 2
    assert versions[1].quote_context_code == "FINAL"
    assert versions[1].config_schema_version == "1.1"
    assert versions[1].config_hash == "5" * 64

    products = cur.execute(
        """
        SELECT
            quote_version_id,
            config_json,
            config_schema_version,
            config_hash
        FROM pricing.quote_product
        WHERE quote_product_id IN (?, ?)
        ORDER BY config_schema_version
        """,
        product_1_id,
        product_2_id,
    ).fetchall()

    assert len(products) == 2

    assert UUID(str(products[0].quote_version_id)) == UUID(
        version_1_id
    )
    assert products[0].config_json == (
        '{"benefit_multiple":3,'
        '"salary_definition":"total_package"}'
    )
    assert products[0].config_hash == "2" * 64

    assert UUID(str(products[1].quote_version_id)) == UUID(
        version_2_id
    )
    assert products[1].config_json == (
        '{"benefit_multiple":4,'
        '"salary_definition":"total_package"}'
    )
    assert products[1].config_hash == "6" * 64

    configs = cur.execute(
        """
        SELECT
            category_config_id,
            quote_product_id,
            scheme_category_id,
            config_json,
            config_schema_version,
            config_hash
        FROM pricing.category_config
        WHERE category_config_id IN (?, ?)
        ORDER BY config_schema_version
        """,
        category_config_1_id,
        category_config_2_id,
    ).fetchall()

    assert len(configs) == 2
    assert configs[0].config_json == '{"benefit_multiple":3}'
    assert configs[0].config_hash == "3" * 64
    assert configs[1].config_json == '{"benefit_multiple":4}'
    assert configs[1].config_hash == "7" * 64

    persisted_input = cur.execute(
        """
        SELECT
            quote_input_id,
            quote_version_id,
            object_id,
            input_number,
            input_role_code
        FROM pricing.quote_input
        WHERE quote_input_id = ?
        """,
        quote_input_id,
    ).fetchone()

    assert persisted_input is not None
    assert UUID(str(persisted_input.quote_version_id)) == UUID(
        version_1_id
    )
    assert UUID(str(persisted_input.object_id)) == UUID(
        object_id
    )
    assert persisted_input.input_number == 1
    assert persisted_input.input_role_code == "PRIMARY"

    # --------------------------------------------------------------
    # Duplicate product/category/version rules are DB-enforced.
    # --------------------------------------------------------------

    with pytest.raises(pyodbc.IntegrityError):
        add_quote_product(
            cur,
            QuoteProductRecord(
                quote_version_id=version_1_id,
                product_id=product_id,
                config_json='{"benefit_multiple":99}',
                config_schema_version="9.9",
                config_hash="8" * 64,
            ),
        )

    # SQL Server marks the transaction as failed only at statement
    # level for this unique-key violation, but explicitly restore the
    # savepoint contract before the next negative assertion.
    cur.execute("SAVE TRANSACTION duplicate_category_probe")

    try:
        add_scheme_category(
            cur,
            quote_version_id=version_1_id,
            category_number=1,
            category_name="Duplicate",
        )
    except pyodbc.IntegrityError:
        cur.execute(
            "ROLLBACK TRANSACTION duplicate_category_probe"
        )
    else:
        raise AssertionError(
            "Duplicate quote-version category was accepted"
        )

    # --------------------------------------------------------------
    # Final proof that version 1 was never rewritten by version 2.
    # --------------------------------------------------------------

    version_1_after = cur.execute(
        """
        SELECT
            config_schema_version,
            config_hash
        FROM pricing.quote_version
        WHERE quote_version_id = ?
        """,
        version_1_id,
    ).fetchone()

    product_1_after = cur.execute(
        """
        SELECT
            config_json,
            config_schema_version,
            config_hash
        FROM pricing.quote_product
        WHERE quote_product_id = ?
        """,
        product_1_id,
    ).fetchone()

    category_1_after = cur.execute(
        """
        SELECT
            config_json,
            config_schema_version,
            config_hash
        FROM pricing.category_config
        WHERE category_config_id = ?
        """,
        category_config_1_id,
    ).fetchone()

    assert version_1_after.config_schema_version == "1.0"
    assert version_1_after.config_hash == "1" * 64

    assert product_1_after.config_json == (
        '{"benefit_multiple":3,'
        '"salary_definition":"total_package"}'
    )
    assert product_1_after.config_schema_version == "1.0"
    assert product_1_after.config_hash == "2" * 64

    assert category_1_after.config_json == (
        '{"benefit_multiple":3}'
    )
    assert category_1_after.config_schema_version == "1.0"
    assert category_1_after.config_hash == "3" * 64
