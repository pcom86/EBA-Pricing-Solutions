"""Unit tests for application-facing pricing persistence orchestration."""

from types import SimpleNamespace
from unittest.mock import Mock

import polars as pl
import pytest

import BackendEngine.pricing_engine.persistence.integration as integration
from BackendEngine.pricing_engine.persistence.mapper import (
    CategoryConfigMapping,
    ProductConfigMapping,
)
from BackendEngine.pricing_engine.persistence.objects import StoredObject
from BackendEngine.pricing_engine.persistence.runs import RunVersions


UUID_1 = "00000000-0000-0000-0000-000000000001"
UUID_2 = "00000000-0000-0000-0000-000000000002"
UUID_3 = "00000000-0000-0000-0000-000000000003"
UUID_4 = "00000000-0000-0000-0000-000000000004"
UUID_5 = "00000000-0000-0000-0000-000000000005"
UUID_6 = "00000000-0000-0000-0000-000000000006"


def _source_object():
    return StoredObject(
        bucket="test-inputs",
        object_key="quote/member.json",
        version_id="quote-version",
        zone="INPUT",
        object_type_code="MEMBER_SOURCE",
        content_type="application/json",
        size_bytes=1,
        sha256="a" * 64,
        original_name="member.json",
    )


def _context(**changes):
    values = {
        "versions": RunVersions(
            engine_version_id=UUID_1,
            basis_version_id=UUID_2,
            assumption_version_id=UUID_3,
        ),
        "quote_version_id": UUID_4,
        "quote_product_ids": {
            "gla": UUID_5,
        },
        "category_config_ids": {
            "gla": {
                1: UUID_6,
            },
        },
        "source_objects": {
            "member": _source_object(),
        },
        "batch_slot": 1,
        "requested_by": None,
        "workbench_version": "unit-test",
        "correlation_id": None,
    }
    values.update(changes)
    return integration.PricingPersistenceContext(
        **values
    )


def test_context_rejects_invalid_batch_slot():
    with pytest.raises(
        ValueError,
        match="batch_slot must be between 1 and 6",
    ):
        _context(batch_slot=0)


@pytest.mark.parametrize(
    ("field", "message"),
    [
        (
            "quote_product_ids",
            "quote_product_ids must not be empty",
        ),
        (
            "category_config_ids",
            "category_config_ids must not be empty",
        ),
        (
            "source_objects",
            "source_objects must not be empty",
        ),
    ],
)
def test_context_rejects_missing_dependency_maps(
    field,
    message,
):
    with pytest.raises(ValueError, match=message):
        _context(**{field: {}})


def test_persist_completed_pricing_prepares_then_persists(
    monkeypatch,
):
    prepared_request = SimpleNamespace(
        marker="prepared"
    )
    persisted_result = SimpleNamespace(
        status_code="COMPLETED"
    )

    prepare = Mock(
        return_value=prepared_request
    )
    persist = Mock(
        return_value=persisted_result
    )

    monkeypatch.setattr(
        integration,
        "prepare_pricing_execution",
        prepare,
    )
    monkeypatch.setattr(
        integration,
        "persist_pricing_execution",
        persist,
    )

    ctr = SimpleNamespace()
    all_results = {
        "gla": pl.DataFrame(
            {
                "member_no": [1],
            }
        ),
    }
    context = _context()

    actual = integration.persist_completed_pricing(
        "Driver={ODBC Driver 18 for SQL Server};",
        ctr=ctr,
        all_results=all_results,
        context=context,
    )

    assert actual is persisted_result

    prepare.assert_called_once_with(
        ctr=ctr,
        all_results=all_results,
        versions=context.versions,
        quote_version_id=context.quote_version_id,
        quote_product_ids=context.quote_product_ids,
        category_config_ids=context.category_config_ids,
        source_objects=context.source_objects,
        batch_slot=1,
        requested_by=None,
        workbench_version="unit-test",
        correlation_id=None,
    )

    persist.assert_called_once_with(
        "Driver={ODBC Driver 18 for SQL Server};",
        prepared_request,
    )


@pytest.mark.parametrize(
    "connection_string",
    ["", "   "],
)
def test_persist_completed_pricing_rejects_empty_connection(
    connection_string,
):
    with pytest.raises(
        ValueError,
        match="connection_string must not be empty",
    ):
        integration.persist_completed_pricing(
            connection_string,
            ctr=SimpleNamespace(),
            all_results={
                "gla": pl.DataFrame(
                    {
                        "member_no": [1],
                    }
                ),
            },
            context=_context(),
        )


def test_persist_completed_pricing_rejects_empty_results():
    with pytest.raises(
        ValueError,
        match="all_results must not be empty",
    ):
        integration.persist_completed_pricing(
            "connection",
            ctr=SimpleNamespace(),
            all_results={},
            context=_context(),
        )



class _Connection:
    def __init__(self, cursor):
        self._cursor = cursor

    def cursor(self):
        return self._cursor


class _Transaction:
    def __init__(self, connection):
        self.connection = connection

    def __enter__(self):
        return self.connection

    def __exit__(
        self,
        exc_type,
        exc_value,
        traceback,
    ):
        return False


def _product_mapping(
    product_key,
    variant,
    suffix,
):
    return ProductConfigMapping(
        product_key=product_key,
        variant=variant,
        config_json=(
            f'{{"product":"{product_key}"}}'
        ),
        config_hash=suffix * 64,
    )


def _category_mapping(
    product_key,
    variant,
    category_number,
    suffix,
    *,
    category_name=None,
    category_flag=None,
):
    return CategoryConfigMapping(
        product_key=product_key,
        variant=variant,
        category_number=category_number,
        category_name=(
            category_name
            or f"Category {category_number}"
        ),
        category_flag=category_flag,
        member_type_code=None,
        benefit_type_code=None,
        config_json=(
            f'{{"category":{category_number}}}'
        ),
        config_hash=suffix * 64,
    )


def test_category_definitions_prefer_explicit_metadata():
    mappings = {
        "gla": [
            _category_mapping(
                "gla",
                "default",
                1,
                "a",
                category_name="Cat 1",
                category_flag="1000.0",
            ),
        ],
        "lsdb": [
            _category_mapping(
                "lsdb",
                "standalone",
                1,
                "b",
                category_name="Category 1",
                category_flag=None,
            ),
        ],
    }

    definitions = (
        integration._build_category_definitions(
            mappings
        )
    )

    assert definitions[1].category_name == "Cat 1"
    assert definitions[1].category_flag == "1000.0"


def test_category_definitions_prefer_later_explicit_metadata():
    mappings = {
        "gla": [
            _category_mapping(
                "gla",
                "default",
                1,
                "a",
                category_name="Category 1",
                category_flag=None,
            ),
        ],
        "lsdb": [
            _category_mapping(
                "lsdb",
                "standalone",
                1,
                "b",
                category_name="Cat 1",
                category_flag="1000.0",
            ),
        ],
    }

    definitions = (
        integration._build_category_definitions(
            mappings
        )
    )

    assert definitions[1].category_name == "Cat 1"
    assert definitions[1].category_flag == "1000.0"


def test_category_definitions_reject_explicit_name_conflict():
    mappings = {
        "gla": [
            _category_mapping(
                "gla",
                "default",
                1,
                "a",
                category_name="Main Members",
            ),
        ],
        "lsdb": [
            _category_mapping(
                "lsdb",
                "standalone",
                1,
                "b",
                category_name="Different Name",
            ),
        ],
    }

    with pytest.raises(
        ValueError,
        match=(
            "Conflicting shared category names "
            "for category 1"
        ),
    ):
        integration._build_category_definitions(
            mappings
        )


def test_category_definitions_reject_explicit_flag_conflict():
    mappings = {
        "gla": [
            _category_mapping(
                "gla",
                "default",
                1,
                "a",
                category_name="Cat 1",
                category_flag="1000.0",
            ),
        ],
        "lsdb": [
            _category_mapping(
                "lsdb",
                "standalone",
                1,
                "b",
                category_name="Cat 1",
                category_flag="2000.0",
            ),
        ],
    }

    with pytest.raises(
        ValueError,
        match=(
            "Conflicting shared category flags "
            "for category 1"
        ),
    ):
        integration._build_category_definitions(
            mappings
        )


def test_establish_quote_product_graph_uses_catalogue_and_adapters(
    monkeypatch,
):
    cursor = SimpleNamespace()
    connection = _Connection(cursor)

    monkeypatch.setattr(
        integration,
        "connect_transaction",
        lambda value: _Transaction(
            connection
        ),
    )

    resolve_products = Mock(
        return_value={
            "gla": 101,
            "lsdb": 102,
        }
    )
    variant_ids = {
        "default": 25,
        "standalone": 26,
    }

    resolve_variant = Mock(
        side_effect=lambda cursor, code: variant_ids[code]
    )

    product_mappings = {
        "gla": _product_mapping(
            "gla",
            "default",
            "a",
        ),
        "lsdb": _product_mapping(
            "lsdb",
            "standalone",
            "b",
        ),
    }
    category_mappings = {
        "gla": [
            _category_mapping(
                "gla",
                "default",
                1,
                "c",
            ),
            _category_mapping(
                "gla",
                "default",
                2,
                "d",
            ),
        ],
        "lsdb": [
            _category_mapping(
                "lsdb",
                "standalone",
                1,
                "e",
            ),
            _category_mapping(
                "lsdb",
                "standalone",
                2,
                "f",
            ),
        ],
    }

    monkeypatch.setattr(
        integration,
        "resolve_product_ids",
        resolve_products,
    )
    monkeypatch.setattr(
        integration,
        "resolve_product_variant_id",
        resolve_variant,
    )
    monkeypatch.setattr(
        integration,
        "map_product_config",
        lambda ctr, key: (
            product_mappings[key]
        ),
    )
    monkeypatch.setattr(
        integration,
        "map_category_configs",
        lambda ctr, key: (
            category_mappings[key]
        ),
    )

    add_scheme_category = Mock(
        side_effect=[
            UUID_1,
            UUID_2,
        ]
    )
    add_quote_product = Mock(
        side_effect=[
            UUID_3,
            UUID_4,
        ]
    )
    add_category_config = Mock(
        side_effect=[
            UUID_5,
            UUID_6,
            "00000000-0000-0000-0000-000000000007",
            "00000000-0000-0000-0000-000000000008",
        ]
    )

    monkeypatch.setattr(
        integration,
        "add_scheme_category",
        add_scheme_category,
    )
    monkeypatch.setattr(
        integration,
        "add_quote_product",
        add_quote_product,
    )
    monkeypatch.setattr(
        integration,
        "add_category_config",
        add_category_config,
    )

    ctr = SimpleNamespace(
        active_products=(
            "gla",
            "lsdb",
        )
    )

    graph = (
        integration.establish_quote_product_graph(
            "connection",
            ctr=ctr,
            quote_version_id=UUID_6,
        )
    )

    resolve_products.assert_called_once_with(
        cursor,
        (
            "gla",
            "lsdb",
        ),
    )

    assert resolve_variant.call_args_list == [
        (
            (cursor, "default"),
            {},
        ),
        (
            (cursor, "standalone"),
            {},
        ),
    ]

    assert graph.quote_version_id == UUID_6
    assert graph.quote_product_ids == {
        "gla": UUID_3,
        "lsdb": UUID_4,
    }
    assert graph.scheme_category_ids == {
        1: UUID_1,
        2: UUID_2,
    }
    assert graph.category_config_ids == {
        "gla": {
            1: UUID_5,
            2: UUID_6,
        },
        "lsdb": {
            1: (
                "00000000-0000-0000-0000-000000000007"
            ),
            2: (
                "00000000-0000-0000-0000-000000000008"
            ),
        },
    }

    assert add_scheme_category.call_count == 2
    assert add_quote_product.call_count == 2
    assert add_category_config.call_count == 4

    first_product_record = (
        add_quote_product.call_args_list[
            0
        ].args[1]
    )
    second_product_record = (
        add_quote_product.call_args_list[
            1
        ].args[1]
    )

    assert first_product_record.product_id == 101
    assert (
        first_product_record.product_variant_id
        == 25
    )
    assert second_product_record.product_id == 102
    assert (
        second_product_record.product_variant_id
        == 26
    )


def test_establish_quote_product_graph_rejects_empty_products():
    with pytest.raises(
        ValueError,
        match="CTR has no active products",
    ):
        integration.establish_quote_product_graph(
            "connection",
            ctr=SimpleNamespace(
                active_products=()
            ),
            quote_version_id=UUID_1,
        )


def test_build_persistence_context_uses_graph_ids():
    graph = integration.QuoteProductGraph(
        quote_version_id=UUID_1,
        quote_product_ids={
            "gla": UUID_2,
        },
        category_config_ids={
            "gla": {
                1: UUID_3,
            },
        },
        scheme_category_ids={
            1: UUID_4,
        },
    )

    source_objects = {
        "member": _source_object(),
    }
    versions = RunVersions(
        engine_version_id=UUID_4,
        basis_version_id=UUID_5,
        assumption_version_id=UUID_6,
    )

    context = integration.build_persistence_context(
        graph=graph,
        versions=versions,
        source_objects=source_objects,
        batch_slot=2,
        workbench_version="stage-2a-test",
    )

    assert context.quote_version_id == UUID_1
    assert context.quote_product_ids == {
        "gla": UUID_2,
    }
    assert context.category_config_ids == {
        "gla": {
            1: UUID_3,
        },
    }
    assert context.source_objects is source_objects
    assert context.batch_slot == 2
    assert (
        context.workbench_version
        == "stage-2a-test"
    )



def _identity(**changes):
    values = {
        "scheme_business_key": "SCHEME-001",
        "scheme_name": "Test Scheme",
        "quote_sequence": 1,
        "quote_type_code": "New Business",
        "quote_group_code": "GAP Core",
        "tender_number": "TENDER-001",
        "external_quote_number": "QUOTE-001",
    }
    values.update(changes)

    return integration.PricingQuoteIdentity(
        **values
    )


@pytest.mark.parametrize(
    ("changes", "message"),
    [
        (
            {
                "scheme_business_key": "",
            },
            "scheme_business_key must not be empty",
        ),
        (
            {
                "scheme_name": "",
            },
            "scheme_name must not be empty",
        ),
        (
            {
                "quote_sequence": 0,
            },
            "quote_sequence must be >= 1",
        ),
        (
            {
                "version_number": 0,
            },
            "version_number must be >= 1",
        ),
    ],
)
def test_quote_identity_rejects_invalid_required_values(
    changes,
    message,
):
    with pytest.raises(
        ValueError,
        match=message,
    ):
        _identity(**changes)


def test_quote_identity_requires_genuine_case_identifier():
    with pytest.raises(
        ValueError,
        match=(
            "At least one genuine case business "
            "identifier is required"
        ),
    ):
        _identity(
            tender_number=None,
            chorus_quote_number=None,
            chorus_gapq=None,
        )


def test_quote_version_hash_is_deterministic():
    from datetime import date

    identity = _identity()

    first = integration.quote_version_config_hash(
        identity=identity,
        calculation_date=date(2025, 9, 4),
        commencement_date=date(2026, 1, 1),
    )

    second = integration.quote_version_config_hash(
        identity=identity,
        calculation_date=date(2025, 9, 4),
        commencement_date=date(2026, 1, 1),
    )

    assert first == second
    assert len(first) == 64


def test_quote_version_hash_changes_with_identity():
    from datetime import date

    first = integration.quote_version_config_hash(
        identity=_identity(
            quote_sequence=1
        ),
        calculation_date=date(2025, 9, 4),
        commencement_date=date(2026, 1, 1),
    )

    second = integration.quote_version_config_hash(
        identity=_identity(
            quote_sequence=2
        ),
        calculation_date=date(2025, 9, 4),
        commencement_date=date(2026, 1, 1),
    )

    assert first != second


def test_establish_quote_parent_graph_composes_adapters(
    monkeypatch,
):
    from datetime import date

    cursor = SimpleNamespace()
    connection = _Connection(cursor)

    monkeypatch.setattr(
        integration,
        "connect_transaction",
        lambda value: _Transaction(
            connection
        ),
    )

    get_case = Mock(return_value=UUID_1)
    get_scheme = Mock(return_value=UUID_2)
    create_quote = Mock(return_value=UUID_3)
    create_version = Mock(return_value=UUID_4)

    monkeypatch.setattr(
        integration,
        "get_or_create_case",
        get_case,
    )
    monkeypatch.setattr(
        integration,
        "get_or_create_scheme",
        get_scheme,
    )
    monkeypatch.setattr(
        integration,
        "create_quote",
        create_quote,
    )
    monkeypatch.setattr(
        integration,
        "create_quote_version",
        create_version,
    )

    identity = _identity()

    graph = integration.establish_quote_parent_graph(
        "connection",
        identity=identity,
        calculation_date=date(2025, 9, 4),
        commencement_date=date(2026, 1, 1),
        created_by=UUID_5,
    )

    get_case.assert_called_once_with(
        cursor,
        chorus_quote_number=None,
        chorus_gapq=None,
        tender_number="TENDER-001",
        created_by=UUID_5,
    )

    get_scheme.assert_called_once_with(
        cursor,
        scheme_business_key="SCHEME-001",
        scheme_name="Test Scheme",
        case_id=UUID_1,
        created_by=UUID_5,
    )

    create_quote.assert_called_once_with(
        cursor,
        scheme_id=UUID_2,
        quote_sequence=1,
        quote_type_code="New Business",
        quote_group_code="GAP Core",
        external_quote_number="QUOTE-001",
        created_by=UUID_5,
    )

    version_record = (
        create_version.call_args.args[1]
    )

    assert version_record.quote_id == UUID_3
    assert version_record.version_number == 1
    assert (
        version_record.calculation_date
        == date(2025, 9, 4)
    )
    assert (
        version_record.commencement_date
        == date(2026, 1, 1)
    )
    assert version_record.status_code == "VALIDATED"
    assert len(version_record.config_hash) == 64

    assert graph.case_id == UUID_1
    assert graph.scheme_id == UUID_2
    assert graph.quote_id == UUID_3
    assert graph.quote_version_id == UUID_4
    assert graph.config_hash == (
        version_record.config_hash
    )


def test_establish_quote_parent_graph_rejects_empty_connection():
    from datetime import date

    with pytest.raises(
        ValueError,
        match="connection_string must not be empty",
    ):
        integration.establish_quote_parent_graph(
            "",
            identity=_identity(),
            calculation_date=date(2025, 9, 4),
        )



def _persistence_plan(**changes):
    values = {
        "identity": _identity(),
        "versions": RunVersions(
            engine_version_id=UUID_1,
            basis_version_id=UUID_2,
            assumption_version_id=UUID_3,
        ),
        "source_objects": {
            "member": _source_object(),
        },
        "batch_slot": 1,
        "workbench_version": "stage-3b1-test",
    }
    values.update(changes)

    return integration.PricingPersistencePlan(
        **values
    )


def test_persistence_plan_rejects_empty_sources():
    with pytest.raises(
        ValueError,
        match="source_objects must not be empty",
    ):
        _persistence_plan(
            source_objects={}
        )


def test_persistence_plan_rejects_invalid_batch_slot():
    with pytest.raises(
        ValueError,
        match="batch_slot must be between 1 and 6",
    ):
        _persistence_plan(
            batch_slot=7
        )


def test_persist_priced_quote_composes_complete_graph(
    monkeypatch,
):
    from datetime import date

    cursor = SimpleNamespace()
    connection = _Connection(cursor)

    parent = integration.QuoteParentGraph(
        case_id=UUID_1,
        scheme_id=UUID_2,
        quote_id=UUID_3,
        quote_version_id=UUID_4,
        config_hash="a" * 64,
    )

    product = integration.QuoteProductGraph(
        quote_version_id=UUID_4,
        quote_product_ids={
            "gla": UUID_5,
        },
        category_config_ids={
            "gla": {
                1: UUID_6,
            },
        },
        scheme_category_ids={
            1: UUID_1,
        },
    )

    execution = SimpleNamespace(
        run_id=UUID_2,
        run_quote_id=UUID_3,
        status_code="COMPLETED",
    )

    establish_parent = Mock(
        return_value=parent
    )
    establish_products = Mock(
        return_value=product
    )
    persist_cursor = Mock(
        return_value=execution
    )

    monkeypatch.setattr(
        integration,
        "connect_transaction",
        lambda value: _Transaction(
            connection
        ),
    )
    monkeypatch.setattr(
        integration,
        "_establish_quote_parent_graph_cursor",
        establish_parent,
    )
    monkeypatch.setattr(
        integration,
        "_establish_quote_product_graph_cursor",
        establish_products,
    )
    monkeypatch.setattr(
        integration,
        "persist_pricing_execution_cursor",
        persist_cursor,
    )

    ctr = SimpleNamespace(
        scheme=SimpleNamespace(
            calculation_date=date(
                2025,
                9,
                4,
            ),
            commencement_date=date(
                2026,
                1,
                1,
            ),
        ),
    )

    all_results = {
        "gla": pl.DataFrame(
            {
                "member_no": [1],
                "category_number": [1],
            }
        ),
    }

    plan = _persistence_plan()

    prepared_request = SimpleNamespace(
        marker="request"
    )

    prepare = Mock(
        return_value=prepared_request
    )

    monkeypatch.setattr(
        integration,
        "prepare_pricing_execution",
        prepare,
    )

    result = integration.persist_priced_quote(
        "connection",
        ctr=ctr,
        all_results=all_results,
        plan=plan,
    )

    assert result.parent_graph is parent
    assert result.product_graph is product
    assert result.execution is execution

    establish_parent.assert_called_once_with(
        cursor,
        identity=plan.identity,
        calculation_date=date(
            2025,
            9,
            4,
        ),
        commencement_date=date(
            2026,
            1,
            1,
        ),
        allocator_staff_id=None,
        doer_staff_id=None,
        checker_staff_id=None,
        created_by=None,
    )

    establish_products.assert_called_once_with(
        cursor,
        ctr=ctr,
        quote_version_id=UUID_4,
    )

    prepare.assert_called_once()

    prepared_kwargs = (
        prepare.call_args.kwargs
    )

    assert prepared_kwargs["ctr"] is ctr
    assert (
        prepared_kwargs["all_results"]
        is all_results
    )
    assert (
        prepared_kwargs["versions"]
        is plan.versions
    )
    assert (
        prepared_kwargs["quote_version_id"]
        == UUID_4
    )
    assert prepared_kwargs[
        "quote_product_ids"
    ] == {
        "gla": UUID_5,
    }
    assert prepared_kwargs[
        "category_config_ids"
    ] == {
        "gla": {
            1: UUID_6,
        },
    }
    assert (
        prepared_kwargs["source_objects"]
        is plan.source_objects
    )
    assert prepared_kwargs["batch_slot"] == 1
    assert (
        prepared_kwargs["workbench_version"]
        == "stage-3b1-test"
    )

    persist_cursor.assert_called_once_with(
        cursor,
        prepared_request,
    )


def test_persist_priced_quote_uses_one_transaction(
    monkeypatch,
):
    from datetime import date

    cursor = SimpleNamespace()
    connection = _Connection(cursor)

    events = []

    class RecordingTransaction:
        def __enter__(self):
            events.append("begin")
            return connection

        def __exit__(
            self,
            exc_type,
            exc_value,
            traceback,
        ):
            events.append(
                "rollback"
                if exc_type is not None
                else "commit"
            )
            return False

    monkeypatch.setattr(
        integration,
        "connect_transaction",
        lambda value: RecordingTransaction(),
    )

    parent = integration.QuoteParentGraph(
        case_id=UUID_1,
        scheme_id=UUID_2,
        quote_id=UUID_3,
        quote_version_id=UUID_4,
        config_hash="a" * 64,
    )

    product = integration.QuoteProductGraph(
        quote_version_id=UUID_4,
        quote_product_ids={
            "gla": UUID_5,
        },
        category_config_ids={
            "gla": {
                1: UUID_6,
            },
        },
        scheme_category_ids={
            1: UUID_1,
        },
    )

    def parent_step(*args, **kwargs):
        events.append("parent")
        return parent

    def product_step(*args, **kwargs):
        events.append("products")
        return product

    def prepare_step(*args, **kwargs):
        events.append("prepare")
        return SimpleNamespace()

    def execution_step(*args, **kwargs):
        events.append("execution")
        return SimpleNamespace(
            status_code="COMPLETED"
        )

    monkeypatch.setattr(
        integration,
        "_establish_quote_parent_graph_cursor",
        parent_step,
    )
    monkeypatch.setattr(
        integration,
        "_establish_quote_product_graph_cursor",
        product_step,
    )
    monkeypatch.setattr(
        integration,
        "prepare_pricing_execution",
        prepare_step,
    )
    monkeypatch.setattr(
        integration,
        "persist_pricing_execution_cursor",
        execution_step,
    )

    ctr = SimpleNamespace(
        scheme=SimpleNamespace(
            calculation_date=date(
                2025,
                9,
                4,
            ),
            commencement_date=None,
        ),
    )

    integration.persist_priced_quote(
        "connection",
        ctr=ctr,
        all_results={
            "gla": pl.DataFrame(
                {
                    "member_no": [1],
                    "category_number": [1],
                }
            ),
        },
        plan=_persistence_plan(),
    )

    assert events == [
        "begin",
        "parent",
        "products",
        "prepare",
        "execution",
        "commit",
    ]


def test_persist_priced_quote_failure_rolls_back_outer_transaction(
    monkeypatch,
):
    from datetime import date

    cursor = SimpleNamespace()
    connection = _Connection(cursor)

    events = []

    class RecordingTransaction:
        def __enter__(self):
            events.append("begin")
            return connection

        def __exit__(
            self,
            exc_type,
            exc_value,
            traceback,
        ):
            events.append(
                "rollback"
                if exc_type is not None
                else "commit"
            )
            return False

    monkeypatch.setattr(
        integration,
        "connect_transaction",
        lambda value: RecordingTransaction(),
    )

    parent = integration.QuoteParentGraph(
        case_id=UUID_1,
        scheme_id=UUID_2,
        quote_id=UUID_3,
        quote_version_id=UUID_4,
        config_hash="a" * 64,
    )

    product = integration.QuoteProductGraph(
        quote_version_id=UUID_4,
        quote_product_ids={
            "gla": UUID_5,
        },
        category_config_ids={
            "gla": {
                1: UUID_6,
            },
        },
        scheme_category_ids={
            1: UUID_1,
        },
    )

    monkeypatch.setattr(
        integration,
        "_establish_quote_parent_graph_cursor",
        lambda *args, **kwargs: parent,
    )
    monkeypatch.setattr(
        integration,
        "_establish_quote_product_graph_cursor",
        lambda *args, **kwargs: product,
    )
    monkeypatch.setattr(
        integration,
        "prepare_pricing_execution",
        lambda *args, **kwargs: SimpleNamespace(),
    )

    def fail_execution(*args, **kwargs):
        events.append("execution-failed")
        raise RuntimeError(
            "forced persistence failure"
        )

    monkeypatch.setattr(
        integration,
        "persist_pricing_execution_cursor",
        fail_execution,
    )

    ctr = SimpleNamespace(
        scheme=SimpleNamespace(
            calculation_date=date(
                2025,
                9,
                4,
            ),
            commencement_date=None,
        ),
    )

    with pytest.raises(
        RuntimeError,
        match="forced persistence failure",
    ):
        integration.persist_priced_quote(
            "connection",
            ctr=ctr,
            all_results={
                "gla": pl.DataFrame(
                    {
                        "member_no": [1],
                        "category_number": [1],
                    }
                ),
            },
            plan=_persistence_plan(),
        )

    assert events == [
        "begin",
        "execution-failed",
        "rollback",
    ]

def test_persist_priced_quote_rejects_missing_calculation_date():
    ctr = SimpleNamespace(
        scheme=SimpleNamespace(
            calculation_date=None,
            commencement_date=None,
        ),
    )

    with pytest.raises(
        ValueError,
        match=(
            "CTR calculation_date must be a date"
        ),
    ):
        integration.persist_priced_quote(
            "connection",
            ctr=ctr,
            all_results={
                "gla": pl.DataFrame(
                    {
                        "member_no": [1],
                    }
                ),
            },
            plan=_persistence_plan(),
        )


def test_persist_priced_quote_rejects_empty_results():
    from datetime import date

    ctr = SimpleNamespace(
        scheme=SimpleNamespace(
            calculation_date=date(
                2025,
                9,
                4,
            ),
            commencement_date=None,
        ),
    )

    with pytest.raises(
        ValueError,
        match="all_results must not be empty",
    ):
        integration.persist_priced_quote(
            "connection",
            ctr=ctr,
            all_results={},
            plan=_persistence_plan(),
        )
