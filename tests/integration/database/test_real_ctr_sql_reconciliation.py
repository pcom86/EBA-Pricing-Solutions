from __future__ import annotations

from decimal import Decimal
import hashlib
import json
import os
from pathlib import Path
import time
import uuid

import polars as pl
import pyodbc
import pytest

from ctr_loader.assumption_loader import get_assumptions
from ctr_loader.basis_loader import get_basis
from ctr_loader.ctr_loader_v2 import load_ctr
from pricing_engine.engine import (
    build_context,
    price_all_products,
)
from pricing_engine.persistence.mapper import (
    map_category_configs,
    map_ext_fc_results,
    map_member_result,
    map_product_config,
    resolve_member_source_role,
)
from pricing_engine.persistence.members import (
    RunMemberRecord,
)
from pricing_engine.persistence.objects import (
    StoredObject,
)
from pricing_engine.persistence.results import (
    money,
)
from pricing_engine.persistence.runs import (
    RunVersions,
)
from pricing_engine.persistence.service import (
    PendingInputObject,
    PendingMemberResult,
    PendingRunMember,
    PricingExecutionRequest,
    persist_pricing_execution,
)


pytestmark = pytest.mark.integration


MEMBER_PRODUCTS = (
    "gla",
    "lsdb",
    "ci",
    "spouse_gla",
    "spouse_lsdb",
    "terminal",
    "accident_death",
    "accident_disability",
    "dismemberment",
    "fc",
    "gip",
    "tip",
    "educate_a_child",
)

EXPECTED_MEMBER_ROLES = (
    "gla_sheet",
    "sp_sheet",
    "fc_sheet",
    "gip_sheet",
    "tip_sheet",
)

EXPECTED_SQL_ANNUAL = Decimal(
    "124382061.1334"
)
EXPECTED_SQL_COVER = Decimal(
    "30228943392.3858"
)


def _connection_string() -> str:
    configured = os.getenv(
        "GAP_PRICING_TEST_DB_CONNECTION_STRING"
    )

    if configured:
        return configured

    server = os.getenv(
        "GAP_PRICING_TEST_DB_SERVER",
        r"localhost\SQLEXPRESS",
    )
    database = os.getenv(
        "GAP_PRICING_TEST_DB_NAME",
        "GapPricingSchemaTest_Mohamed",
    )
    driver = os.getenv(
        "GAP_PRICING_TEST_DB_DRIVER",
        "ODBC Driver 18 for SQL Server",
    )

    return (
        f"DRIVER={{{driver}}};"
        f"SERVER={server};"
        f"DATABASE={database};"
        "Trusted_Connection=yes;"
        "Encrypt=no;"
        "TrustServerCertificate=yes;"
    )


def _require_real_sql_gate() -> Path:
    if (
        os.getenv(
            "GAP_RUN_REAL_SQL_RECONCILIATION"
        )
        != "1"
    ):
        pytest.skip(
            "Set GAP_RUN_REAL_SQL_RECONCILIATION=1 "
            "to run the 180k-row SQL reconciliation."
        )

    path_text = os.getenv(
        "GAP_REAL_CTR_PATH"
    )

    if not path_text:
        pytest.skip(
            "Set GAP_REAL_CTR_PATH to the real CTR."
        )

    path = Path(path_text)

    if not path.exists():
        pytest.fail(
            f"GAP_REAL_CTR_PATH does not exist: {path}"
        )

    return path


def _backend_root() -> Path:
    return (
        Path(__file__).resolve().parents[3]
        / "BackendEngine"
    )


def _canonical_member_json(
    row: dict,
) -> str:
    """Preserve the raw source row in valid canonical JSON."""
    return json.dumps(
        row,
        default=str,
        ensure_ascii=False,
        sort_keys=True,
        separators=(",", ":"),
    )


def _object_hash(
    ctr_fingerprint: str,
    role: str,
) -> str:
    return hashlib.sha256(
        (
            ctr_fingerprint
            + ":"
            + role
        ).encode("utf-8")
    ).hexdigest()


def _quantized_sum(
    frames: dict[str, pl.DataFrame],
    column: str,
) -> Decimal:
    total = Decimal("0")

    for product, frame in frames.items():
        if product == "ext_fc":
            continue

        active = (
            frame.filter(
                pl.col("product_active")
            )
            if "product_active" in frame.columns
            else frame
        )

        if column not in active.columns:
            continue

        for value in active[column].to_list():
            if value is not None:
                total += money(
                    value,
                    column,
                )

    return total


def _create_product_graph(
    cur,
    seeded,
    ctr,
):
    """Create 14 quote products and 84 category configurations."""
    family_id = cur.execute(
        """
        INSERT INTO pricing.product_family (
            code,
            display_name
        )
        OUTPUT INSERTED.product_family_id
        VALUES (?, ?)
        """,
        f"REAL-{uuid.uuid4().hex[:18]}",
        "Real CTR SQL reconciliation",
    ).fetchval()

    scheme_category_ids = {}

    for category_number in range(1, 7):
        scheme_category_id = str(
            uuid.uuid4()
        )

        cur.execute(
            """
            INSERT INTO pricing.scheme_category (
                scheme_category_id,
                quote_version_id,
                category_number,
                category_name
            )
            VALUES (?, ?, ?, ?)
            """,
            scheme_category_id,
            seeded["quote_version"],
            category_number,
            f"Category {category_number}",
        )

        scheme_category_ids[
            category_number
        ] = scheme_category_id

    quote_product_ids = {}
    category_config_ids = {}
    product_ids = []

    for product_index, product_key in enumerate(
        ctr.active_products,
        start=1,
    ):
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
            (
                f"REAL-{product_index}-"
                f"{uuid.uuid4().hex[:12]}"
            ),
            product_key,
            family_id,
            product_key,
        ).fetchval()

        product_ids.append(product_id)

        product_mapping = map_product_config(
            ctr,
            product_key,
        )

        quote_product_id = str(
            uuid.uuid4()
        )

        cur.execute(
            """
            INSERT INTO pricing.quote_product (
                quote_product_id,
                quote_version_id,
                product_id,
                config_json,
                config_schema_version,
                config_hash
            )
            VALUES (?, ?, ?, ?, '1.0', ?)
            """,
            quote_product_id,
            seeded["quote_version"],
            product_id,
            product_mapping.config_json,
            product_mapping.config_hash,
        )

        quote_product_ids[
            product_key
        ] = quote_product_id

        category_mappings = map_category_configs(
            ctr,
            product_key,
        )

        assert len(category_mappings) == 6

        product_category_ids = {}

        for category_mapping in (
            category_mappings
        ):
            category_number = (
                category_mapping.category_number
            )
            category_config_id = str(
                uuid.uuid4()
            )

            cur.execute(
                """
                INSERT INTO pricing.category_config (
                    category_config_id,
                    quote_product_id,
                    scheme_category_id,
                    config_json,
                    config_schema_version,
                    config_hash
                )
                VALUES (?, ?, ?, ?, '1.0', ?)
                """,
                category_config_id,
                quote_product_id,
                scheme_category_ids[
                    category_number
                ],
                category_mapping.config_json,
                category_mapping.config_hash,
            )

            product_category_ids[
                category_number
            ] = category_config_id

        category_config_ids[
            product_key
        ] = product_category_ids

    assert len(quote_product_ids) == 14

    assert sum(
        len(value)
        for value in category_config_ids.values()
    ) == 84

    return {
        "family_id": family_id,
        "product_ids": product_ids,
        "scheme_category_ids": (
            scheme_category_ids
        ),
        "quote_product_ids": (
            quote_product_ids
        ),
        "category_config_ids": (
            category_config_ids
        ),
    }


def _build_source_objects(
    ctr,
    staff_id,
    benchmark_key,
):
    objects = []

    for role in EXPECTED_MEMBER_ROLES:
        frame = ctr.members[role]

        objects.append(
            PendingInputObject(
                local_object_key=role,
                record=StoredObject(
                    bucket=(
                        "gap-pricing-real-"
                        "reconciliation"
                    ),
                    object_key=(
                        f"{benchmark_key}/{role}.json"
                    ),
                    version_id=(
                        ctr.ctr_fingerprint
                    ),
                    zone="INPUT",
                    object_type_code=(
                        "MEMBER_SOURCE"
                    ),
                    content_type=(
                        "application/json"
                    ),
                    size_bytes=max(
                        1,
                        frame.estimated_size(),
                    ),
                    sha256=_object_hash(
                        ctr.ctr_fingerprint,
                        role,
                    ),
                    original_name=(
                        f"{role}.json"
                    ),
                    created_by=staff_id,
                ),
            )
        )

    return tuple(objects)


def _build_run_members(
    ctr,
    placeholder_object_id,
):
    pending = []

    for role in EXPECTED_MEMBER_ROLES:
        frame = ctr.members[role]

        assert frame.height == 10_000

        for source_index, row in enumerate(
            frame.iter_rows(named=True)
        ):
            member_no = source_index + 1

            pending.append(
                PendingRunMember(
                    local_member_key=(
                        f"{role}:{member_no}"
                    ),
                    local_object_key=role,
                    record=RunMemberRecord(
                        # Service replaces both the run quote
                        # and source object identifiers.
                        run_quote_id=(
                            placeholder_object_id
                        ),
                        source_object_id=(
                            placeholder_object_id
                        ),
                        source_row_index=(
                            source_index
                        ),
                        raw_member_json=(
                            _canonical_member_json(
                                row
                            )
                        ),
                    ),
                )
            )

    assert len(pending) == 50_000

    return tuple(pending)


def _build_member_results(
    results,
    ctr,
    graph,
    placeholder_run_quote_id,
):
    pending = []

    for product_key in MEMBER_PRODUCTS:
        frame = results[product_key]

        role = resolve_member_source_role(
            product_key,
            ctr,
        )

        quote_product_id = (
            graph["quote_product_ids"][
                product_key
            ]
        )

        category_ids = (
            graph["category_config_ids"][
                product_key
            ]
        )

        for row in frame.iter_rows(
            named=True
        ):
            member_no = int(
                row["member_no"]
            )
            category_number = int(
                row["category_number"]
            )

            dto = map_member_result(
                row,
                run_quote_id=(
                    placeholder_run_quote_id
                ),
                run_member_id=1,
                quote_product_id=(
                    quote_product_id
                ),
                category_config_id=(
                    category_ids[
                        category_number
                    ]
                ),
            )

            pending.append(
                PendingMemberResult(
                    local_member_key=(
                        f"{role}:{member_no}"
                    ),
                    record=dto,
                )
            )

    assert len(pending) == 130_000

    return tuple(pending)


def _build_ext_fc_results(
    results,
    graph,
    placeholder_run_quote_id,
):
    rows = map_ext_fc_results(
        results["ext_fc"],
        run_quote_id=placeholder_run_quote_id,
        quote_product_id=(
            graph["quote_product_ids"][
                "ext_fc"
            ]
        ),
        category_config_ids=(
            graph["category_config_ids"][
                "ext_fc"
            ]
        ),
    )

    assert len(rows) == 30

    return tuple(rows)


def _cleanup_benchmark(
    connection_string,
    *,
    run_id,
    run_quote_id,
    stored_object_ids,
    graph,
):
    """Delete only rows created by this benchmark."""
    connection = pyodbc.connect(
        connection_string,
        autocommit=True,
    )

    try:
        cur = connection.cursor()

        if run_id is not None:
            cur.execute(
                """
                DELETE FROM pricing.run_status_event
                WHERE run_id = ?
                """,
                run_id,
            )

        if run_quote_id is not None:
            cur.execute(
                """
                DELETE FROM pricing.member_edit
                WHERE run_member_id IN (
                    SELECT run_member_id
                    FROM pricing.run_member
                    WHERE run_quote_id = ?
                )
                """,
                run_quote_id,
            )
            cur.execute(
                """
                DELETE FROM pricing.member_pricing_result
                WHERE run_quote_id = ?
                """,
                run_quote_id,
            )
            cur.execute(
                """
                DELETE FROM pricing.ext_fc_rate_result
                WHERE run_quote_id = ?
                """,
                run_quote_id,
            )
            cur.execute(
                """
                DELETE FROM pricing.pricing_result
                WHERE run_quote_id = ?
                """,
                run_quote_id,
            )
            cur.execute(
                """
                DELETE FROM pricing.run_member
                WHERE run_quote_id = ?
                """,
                run_quote_id,
            )

        if run_id is not None:
            cur.execute(
                """
                DELETE FROM pricing.run_quote
                WHERE run_id = ?
                """,
                run_id,
            )
            cur.execute(
                """
                DELETE FROM pricing.run
                WHERE run_id = ?
                """,
                run_id,
            )

        if stored_object_ids:
            placeholders = ",".join(
                "?"
                for _ in stored_object_ids
            )
            cur.execute(
                f"""
                DELETE FROM pricing.stored_object
                WHERE object_id IN (
                    {placeholders}
                )
                """,
                *stored_object_ids,
            )

        if graph:
            quote_product_ids = list(
                graph[
                    "quote_product_ids"
                ].values()
            )

            if quote_product_ids:
                placeholders = ",".join(
                    "?"
                    for _ in quote_product_ids
                )
                cur.execute(
                    f"""
                    DELETE FROM pricing.category_config
                    WHERE quote_product_id IN (
                        {placeholders}
                    )
                    """,
                    *quote_product_ids,
                )
                cur.execute(
                    f"""
                    DELETE FROM pricing.quote_product
                    WHERE quote_product_id IN (
                        {placeholders}
                    )
                    """,
                    *quote_product_ids,
                )

            scheme_category_ids = list(
                graph[
                    "scheme_category_ids"
                ].values()
            )

            if scheme_category_ids:
                placeholders = ",".join(
                    "?"
                    for _ in scheme_category_ids
                )
                cur.execute(
                    f"""
                    DELETE FROM pricing.scheme_category
                    WHERE scheme_category_id IN (
                        {placeholders}
                    )
                    """,
                    *scheme_category_ids,
                )

            product_ids = graph[
                "product_ids"
            ]

            if product_ids:
                placeholders = ",".join(
                    "?"
                    for _ in product_ids
                )
                cur.execute(
                    f"""
                    DELETE FROM pricing.product
                    WHERE product_id IN (
                        {placeholders}
                    )
                    """,
                    *product_ids,
                )

            cur.execute(
                """
                DELETE FROM pricing.product_family
                WHERE product_family_id = ?
                """,
                graph["family_id"],
            )

    finally:
        connection.close()


def test_real_ctr_sql_reconciliation(
    db,
    cur,
    seeded,
):
    ctr_path = _require_real_sql_gate()

    backend = _backend_root()

    basis_path = (
        backend
        / "basis_snapshots"
        / "basis_v2026_08"
    )
    assumption_path = (
        backend
        / "assumption_snapshots"
        / "assumption_A2026_08"
    )

    timings = {}
    total_start = time.perf_counter()

    stage = time.perf_counter()
    basis = get_basis(basis_path)
    assumptions = get_assumptions(
        assumption_path
    )
    timings["snapshots"] = (
        time.perf_counter() - stage
    )

    stage = time.perf_counter()
    ctr = load_ctr(ctr_path)
    timings["ctr_load"] = (
        time.perf_counter() - stage
    )

    stage = time.perf_counter()
    context = build_context(
        ctr,
        assumptions,
    )
    results = price_all_products(
        ctr,
        basis,
        assumptions,
        context,
    )
    timings["pricing"] = (
        time.perf_counter() - stage
    )

    assert len(results) == 14

    expected_annual = _quantized_sum(
        results,
        "total_annual_premium",
    )
    expected_cover = _quantized_sum(
        results,
        "total_cover",
    )

    assert expected_annual == (
        EXPECTED_SQL_ANNUAL
    )
    assert expected_cover == (
        EXPECTED_SQL_COVER
    )

    benchmark_key = str(
        uuid.uuid4()
    )
    correlation_id = str(
        uuid.uuid4()
    )

    graph = {}
    execution = None
    stored_object_ids = ()
    run_id = None
    run_quote_id = None

    connection_string = (
        _connection_string()
    )

    try:
        stage = time.perf_counter()

        graph = _create_product_graph(
            cur,
            seeded,
            ctr,
        )

        # Commit dependency graph so the independently connected
        # atomic persistence service can reference it.
        db.commit()

        timings["dependency_graph"] = (
            time.perf_counter() - stage
        )

        placeholder_id = str(
            uuid.uuid4()
        )

        stage = time.perf_counter()

        pending_objects = (
            _build_source_objects(
                ctr,
                seeded["staff"],
                benchmark_key,
            )
        )
        pending_members = (
            _build_run_members(
                ctr,
                placeholder_id,
            )
        )

        timings["member_dtos"] = (
            time.perf_counter() - stage
        )

        stage = time.perf_counter()

        pending_results = (
            _build_member_results(
                results,
                ctr,
                graph,
                placeholder_id,
            )
        )

        ext_fc_rows = (
            _build_ext_fc_results(
                results,
                graph,
                placeholder_id,
            )
        )

        timings["result_dtos"] = (
            time.perf_counter() - stage
        )

        request = PricingExecutionRequest(
            versions=RunVersions(
                engine_version_id=seeded[
                    "engine_version"
                ],
                basis_version_id=seeded[
                    "basis_version"
                ],
                assumption_version_id=seeded[
                    "assumption_version"
                ],
            ),
            quote_version_id=seeded[
                "quote_version"
            ],
            batch_slot=1,
            pending_input_objects=(
                pending_objects
            ),
            run_members=pending_members,
            member_results=(
                pending_results
            ),
            ext_fc_rate_results=(
                ext_fc_rows
            ),
            requested_by=seeded[
                "staff"
            ],
            workbench_version=(
                "real-ctr-sql-reconciliation"
            ),
            correlation_id=(
                correlation_id
            ),
        )

        stage = time.perf_counter()

        execution = (
            persist_pricing_execution(
                connection_string,
                request,
            )
        )

        timings["sql_persistence"] = (
            time.perf_counter() - stage
        )

        run_id = execution.run_id
        run_quote_id = (
            execution.run_quote_id
        )
        stored_object_ids = (
            execution.stored_object_ids
        )

        assert execution.status_code == (
            "COMPLETED"
        )
        assert len(
            execution.run_member_ids
        ) == 50_000
        assert (
            execution.member_result_count
            == 130_000
        )
        assert len(
            execution.ext_fc_rate_result_ids
        ) == 30
        assert len(
            execution.stored_object_ids
        ) == 5

        stage = time.perf_counter()

        verify = pyodbc.connect(
            connection_string,
            autocommit=True,
        )

        try:
            vcur = verify.cursor()

            status_code = vcur.execute(
                """
                SELECT status_code
                FROM pricing.run
                WHERE run_id = ?
                """,
                execution.run_id,
            ).fetchval()

            counts = vcur.execute(
                """
                SELECT
                    (
                        SELECT COUNT(*)
                        FROM pricing.run_quote
                        WHERE run_id = ?
                    ) AS run_quotes,
                    (
                        SELECT COUNT(*)
                        FROM pricing.run_member
                        WHERE run_quote_id = ?
                    ) AS run_members,
                    (
                        SELECT COUNT(*)
                        FROM pricing.member_pricing_result
                        WHERE run_quote_id = ?
                    ) AS member_results,
                    (
                        SELECT COUNT(*)
                        FROM pricing.ext_fc_rate_result
                        WHERE run_quote_id = ?
                    ) AS ext_fc_rows
                """,
                execution.run_id,
                execution.run_quote_id,
                execution.run_quote_id,
                execution.run_quote_id,
            ).fetchone()

            totals = vcur.execute(
                """
                SELECT
                    COALESCE(
                        SUM(total_annual_premium),
                        0
                    ) AS annual_premium,
                    COALESCE(
                        SUM(total_cover),
                        0
                    ) AS total_cover
                FROM pricing.member_pricing_result
                WHERE run_quote_id = ?
                """,
                execution.run_quote_id,
            ).fetchone()

            product_counts = vcur.execute(
                """
                SELECT COUNT(DISTINCT quote_product_id)
                FROM pricing.member_pricing_result
                WHERE run_quote_id = ?
                """,
                execution.run_quote_id,
            ).fetchval()

            ext_product_count = vcur.execute(
                """
                SELECT COUNT(DISTINCT quote_product_id)
                FROM pricing.ext_fc_rate_result
                WHERE run_quote_id = ?
                """,
                execution.run_quote_id,
            ).fetchval()

        finally:
            verify.close()

        timings["sql_verification"] = (
            time.perf_counter() - stage
        )

        assert status_code == "COMPLETED"
        assert counts.run_quotes == 1
        assert counts.run_members == 50_000
        assert counts.member_results == (
            130_000
        )
        assert counts.ext_fc_rows == 30

        assert totals.annual_premium == (
            EXPECTED_SQL_ANNUAL
        )
        assert totals.total_cover == (
            EXPECTED_SQL_COVER
        )

        assert totals.annual_premium == (
            expected_annual
        )
        assert totals.total_cover == (
            expected_cover
        )

        assert product_counts == 13
        assert ext_product_count == 1

        timings["total_before_cleanup"] = (
            time.perf_counter()
            - total_start
        )

        print(
            "REAL CTR SQL RECONCILIATION",
            {
                "counts": {
                    "products": 14,
                    "category_configs": 84,
                    "run_members": (
                        counts.run_members
                    ),
                    "member_results": (
                        counts.member_results
                    ),
                    "ext_fc_rows": (
                        counts.ext_fc_rows
                    ),
                },
                "totals": {
                    "annual_premium": str(
                        totals.annual_premium
                    ),
                    "total_cover": str(
                        totals.total_cover
                    ),
                },
                "timings_seconds": {
                    key: round(value, 3)
                    for key, value
                    in timings.items()
                },
            },
        )

    finally:
        cleanup_start = (
            time.perf_counter()
        )

        _cleanup_benchmark(
            connection_string,
            run_id=run_id,
            run_quote_id=run_quote_id,
            stored_object_ids=(
                stored_object_ids
            ),
            graph=graph,
        )

        cleanup_elapsed = (
            time.perf_counter()
            - cleanup_start
        )

        print(
            "REAL CTR SQL CLEANUP",
            {
                "seconds": round(
                    cleanup_elapsed,
                    3,
                ),
                "correlation_id": (
                    correlation_id
                ),
            },
        )
