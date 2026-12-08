"""Application-facing orchestration for pricing execution persistence.

The pricing engine remains independent of SQL. Application runners call this
module only after pricing has completed and the immutable quote dependency
graph has been established.
"""

from __future__ import annotations

from dataclasses import dataclass
from datetime import date
from typing import Mapping
from uuid import UUID

import polars as pl

from .catalog import (
    resolve_product_ids,
    resolve_product_variant_id,
)
from .connection import connect_transaction
from .mapper import (
    canonical_json,
    map_category_configs,
    map_product_config,
    sha256_text,
)
from .objects import StoredObject
from .preparation import prepare_pricing_execution
from .quotes import (
    CategoryConfigRecord,
    QuoteProductRecord,
    QuoteVersionRecord,
    add_category_config,
    add_quote_product,
    add_scheme_category,
    create_quote,
    create_quote_version,
    get_or_create_case,
    get_or_create_scheme,
)
from .runs import RunVersions
from .service import (
    PricingExecutionResult,
    persist_pricing_execution,
    persist_pricing_execution_cursor,
)


@dataclass(frozen=True, slots=True)
class PricingPersistenceContext:
    """SQL identifiers and metadata required for one priced quote."""

    versions: RunVersions
    quote_version_id: UUID | str
    quote_product_ids: Mapping[str, UUID | str]
    category_config_ids: Mapping[
        str,
        Mapping[int, UUID | str],
    ]
    source_objects: Mapping[str, StoredObject]
    batch_slot: int = 1
    requested_by: UUID | str | None = None
    workbench_version: str | None = None
    correlation_id: UUID | str | None = None

    def __post_init__(self) -> None:
        if not 1 <= self.batch_slot <= 6:
            raise ValueError(
                "batch_slot must be between 1 and 6"
            )

        if not self.quote_product_ids:
            raise ValueError(
                "quote_product_ids must not be empty"
            )

        if not self.category_config_ids:
            raise ValueError(
                "category_config_ids must not be empty"
            )

        if not self.source_objects:
            raise ValueError(
                "source_objects must not be empty"
            )


@dataclass(frozen=True, slots=True)
class PricingQuoteIdentity:
    """Caller-supplied durable identity for one quote lineage."""

    scheme_business_key: str
    scheme_name: str
    quote_sequence: int
    quote_type_code: str
    quote_group_code: str
    chorus_quote_number: str | None = None
    chorus_gapq: str | None = None
    tender_number: str | None = None
    external_quote_number: str | None = None
    version_number: int = 1
    quote_context_code: str = "TECHNICAL"
    status_code: str = "VALIDATED"
    config_schema_version: str = "1.0"

    def __post_init__(self) -> None:
        if not self.scheme_business_key.strip():
            raise ValueError(
                "scheme_business_key must not be empty"
            )

        if not self.scheme_name.strip():
            raise ValueError(
                "scheme_name must not be empty"
            )

        if self.quote_sequence < 1:
            raise ValueError(
                "quote_sequence must be >= 1"
            )

        if self.version_number < 1:
            raise ValueError(
                "version_number must be >= 1"
            )

        required_text = {
            "quote_type_code": self.quote_type_code,
            "quote_group_code": self.quote_group_code,
            "quote_context_code": (
                self.quote_context_code
            ),
            "status_code": self.status_code,
            "config_schema_version": (
                self.config_schema_version
            ),
        }

        for field_name, value in required_text.items():
            if not value.strip():
                raise ValueError(
                    f"{field_name} must not be empty"
                )

        case_identifiers = (
            self.chorus_quote_number,
            self.chorus_gapq,
            self.tender_number,
        )

        if not any(
            value is not None
            and str(value).strip()
            for value in case_identifiers
        ):
            raise ValueError(
                "At least one genuine case business "
                "identifier is required"
            )


@dataclass(frozen=True, slots=True)
class QuoteParentGraph:
    """Case, scheme, quote and immutable quote-version identifiers."""

    case_id: str
    scheme_id: str
    quote_id: str
    quote_version_id: str
    config_hash: str


def _quote_version_config_payload(
    *,
    identity: PricingQuoteIdentity,
    calculation_date: date,
    commencement_date: date | None,
) -> dict:
    """Build the canonical quote-version metadata payload."""
    return {
        "calculation_date": (
            calculation_date.isoformat()
        ),
        "commencement_date": (
            None
            if commencement_date is None
            else commencement_date.isoformat()
        ),
        "external_quote_number": (
            identity.external_quote_number
        ),
        "quote_context_code": (
            identity.quote_context_code
        ),
        "quote_group_code": (
            identity.quote_group_code
        ),
        "quote_sequence": (
            identity.quote_sequence
        ),
        "quote_type_code": (
            identity.quote_type_code
        ),
        "scheme_business_key": (
            identity.scheme_business_key
        ),
        "status_code": (
            identity.status_code
        ),
        "version_number": (
            identity.version_number
        ),
    }


def quote_version_config_hash(
    *,
    identity: PricingQuoteIdentity,
    calculation_date: date,
    commencement_date: date | None,
) -> str:
    """Hash immutable quote-version metadata deterministically."""
    payload = _quote_version_config_payload(
        identity=identity,
        calculation_date=calculation_date,
        commencement_date=commencement_date,
    )

    return sha256_text(
        canonical_json(payload)
    )


def _establish_quote_parent_graph_cursor(
    cursor,
    *,
    identity: PricingQuoteIdentity,
    calculation_date: date,
    commencement_date: date | None = None,
    allocator_staff_id: UUID | str | None = None,
    doer_staff_id: UUID | str | None = None,
    checker_staff_id: UUID | str | None = None,
    created_by: UUID | str | None = None,
) -> QuoteParentGraph:
    """Create one parent quote graph in a single SQL transaction.

    Business identity is supplied explicitly by the application. This function
    never derives Chorus, tender or scheme identifiers from a CTR fingerprint,
    file name or scheme display name.
    """
    if not isinstance(calculation_date, date):
        raise TypeError(
            "calculation_date must be a date"
        )

    if (
        commencement_date is not None
        and not isinstance(
            commencement_date,
            date,
        )
    ):
        raise TypeError(
            "commencement_date must be a date or None"
        )

    config_hash = quote_version_config_hash(
        identity=identity,
        calculation_date=calculation_date,
        commencement_date=commencement_date,
    )


    case_id = get_or_create_case(
        cursor,
        chorus_quote_number=(
            identity.chorus_quote_number
        ),
        chorus_gapq=(
            identity.chorus_gapq
        ),
        tender_number=(
            identity.tender_number
        ),
        created_by=created_by,
    )

    scheme_id = get_or_create_scheme(
        cursor,
        scheme_business_key=(
            identity.scheme_business_key
        ),
        scheme_name=identity.scheme_name,
        case_id=case_id,
        created_by=created_by,
    )

    quote_id = create_quote(
        cursor,
        scheme_id=scheme_id,
        quote_sequence=(
            identity.quote_sequence
        ),
        quote_type_code=(
            identity.quote_type_code
        ),
        quote_group_code=(
            identity.quote_group_code
        ),
        external_quote_number=(
            identity.external_quote_number
        ),
        created_by=created_by,
    )

    quote_version_id = create_quote_version(
        cursor,
        QuoteVersionRecord(
            quote_id=quote_id,
            version_number=(
                identity.version_number
            ),
            calculation_date=(
                calculation_date
            ),
            commencement_date=(
                commencement_date
            ),
            quote_context_code=(
                identity.quote_context_code
            ),
            allocator_staff_id=(
                allocator_staff_id
            ),
            doer_staff_id=(
                doer_staff_id
            ),
            checker_staff_id=(
                checker_staff_id
            ),
            status_code=(
                identity.status_code
            ),
            config_schema_version=(
                identity.config_schema_version
            ),
            config_hash=config_hash,
            created_by=created_by,
        ),
    )
    return QuoteParentGraph(
        case_id=str(case_id),
        scheme_id=str(scheme_id),
        quote_id=str(quote_id),
        quote_version_id=str(
            quote_version_id
        ),
        config_hash=config_hash,
    )


@dataclass(frozen=True, slots=True)
class QuoteProductGraph:
    """Quote-specific product and category identifiers."""

    quote_version_id: str
    quote_product_ids: dict[str, str]
    category_config_ids: dict[
        str,
        dict[int, str],
    ]
    scheme_category_ids: dict[int, str]


@dataclass(frozen=True, slots=True)
class _SchemeCategoryDefinition:
    category_number: int
    category_name: str
    category_flag: str | None


def establish_quote_parent_graph(
    connection_string: str,
    *,
    identity: PricingQuoteIdentity,
    calculation_date: date,
    commencement_date: date | None = None,
    allocator_staff_id: UUID | str | None = None,
    doer_staff_id: UUID | str | None = None,
    checker_staff_id: UUID | str | None = None,
    created_by: UUID | str | None = None,
) -> QuoteParentGraph:
    """Create one parent quote graph in a single SQL transaction.

    Business identity is supplied explicitly by the application. This function
    never derives Chorus, tender or scheme identifiers from a CTR fingerprint,
    file name or scheme display name.
    """
    if not connection_string.strip():
        raise ValueError(
            "connection_string must not be empty"
        )

    if not isinstance(calculation_date, date):
        raise TypeError(
            "calculation_date must be a date"
        )

    if (
        commencement_date is not None
        and not isinstance(
            commencement_date,
            date,
        )
    ):
        raise TypeError(
            "commencement_date must be a date or None"
        )

    config_hash = quote_version_config_hash(
        identity=identity,
        calculation_date=calculation_date,
        commencement_date=commencement_date,
    )

    with connect_transaction(
        connection_string
    ) as connection:
        return _establish_quote_parent_graph_cursor(
            connection.cursor(),
            identity=identity,
            calculation_date=calculation_date,
            commencement_date=commencement_date,
            allocator_staff_id=allocator_staff_id,
            doer_staff_id=doer_staff_id,
            checker_staff_id=checker_staff_id,
            created_by=created_by,
        )


def _default_category_name(
    category_number: int,
) -> str:
    return f"Category {category_number}"


def _merge_category_definition(
    existing: _SchemeCategoryDefinition,
    candidate: _SchemeCategoryDefinition,
) -> _SchemeCategoryDefinition:
    """Merge explicit metadata over mapper-generated fallback values."""
    if (
        existing.category_number
        != candidate.category_number
    ):
        raise ValueError(
            "Cannot merge different category numbers"
        )

    fallback_name = _default_category_name(
        existing.category_number
    )

    existing_name_is_explicit = (
        existing.category_name != fallback_name
    )
    candidate_name_is_explicit = (
        candidate.category_name != fallback_name
    )

    if (
        existing_name_is_explicit
        and candidate_name_is_explicit
        and existing.category_name
        != candidate.category_name
    ):
        raise ValueError(
            "Conflicting shared category names "
            f"for category {existing.category_number}: "
            f"{existing.category_name!r} != "
            f"{candidate.category_name!r}"
        )

    if (
        existing.category_flag is not None
        and candidate.category_flag is not None
        and existing.category_flag
        != candidate.category_flag
    ):
        raise ValueError(
            "Conflicting shared category flags "
            f"for category {existing.category_number}: "
            f"{existing.category_flag!r} != "
            f"{candidate.category_flag!r}"
        )

    category_name = (
        candidate.category_name
        if candidate_name_is_explicit
        else existing.category_name
    )

    category_flag = (
        existing.category_flag
        if existing.category_flag is not None
        else candidate.category_flag
    )

    return _SchemeCategoryDefinition(
        category_number=existing.category_number,
        category_name=category_name,
        category_flag=category_flag,
    )


def _build_category_definitions(
    category_mappings,
) -> dict[int, _SchemeCategoryDefinition]:
    """Coalesce shared category metadata across product mappings."""
    definitions: dict[
        int,
        _SchemeCategoryDefinition,
    ] = {}

    for mappings in category_mappings.values():
        for mapping in mappings:
            candidate = _SchemeCategoryDefinition(
                category_number=(
                    mapping.category_number
                ),
                category_name=(
                    mapping.category_name
                ),
                category_flag=(
                    mapping.category_flag
                ),
            )

            existing = definitions.get(
                mapping.category_number
            )

            if existing is None:
                definitions[
                    mapping.category_number
                ] = candidate
                continue

            definitions[
                mapping.category_number
            ] = _merge_category_definition(
                existing,
                candidate,
            )

    if not definitions:
        raise ValueError(
            "No category configurations were mapped"
        )

    return definitions


def _establish_quote_product_graph_cursor(
    cursor,
    *,
    ctr,
    quote_version_id: UUID | str,
) -> QuoteProductGraph:
    """Create the product/category graph for an existing quote version.

    The function does not create case, scheme, quote, or quote-version rows.
    All graph rows are committed atomically.
    """
    active_products = tuple(
        dict.fromkeys(
            getattr(
                ctr,
                "active_products",
                (),
            )
        )
    )

    if not active_products:
        raise ValueError(
            "CTR has no active products"
        )

    product_mappings = {
        product_key: map_product_config(
            ctr,
            product_key,
        )
        for product_key in active_products
    }

    category_mappings = {
        product_key: map_category_configs(
            ctr,
            product_key,
        )
        for product_key in active_products
    }

    category_definitions = (
        _build_category_definitions(
            category_mappings
        )
    )


    product_ids = resolve_product_ids(
        cursor,
        active_products,
    )

    required_variants = {
        mapping.variant
        for mapping in product_mappings.values()
    }

    variant_ids = {
        variant: resolve_product_variant_id(
            cursor,
            variant,
        )
        for variant in sorted(
            required_variants
        )
    }

    scheme_category_ids = {}

    for category_number in sorted(
        category_definitions
    ):
        definition = category_definitions[
            category_number
        ]

        scheme_category_ids[
            category_number
        ] = add_scheme_category(
            cursor,
            quote_version_id=(
                quote_version_id
            ),
            category_number=(
                category_number
            ),
            category_name=(
                definition.category_name
            ),
            category_flag=(
                definition.category_flag
            ),
        )

    quote_product_ids = {}
    category_config_ids = {}

    for product_key in active_products:
        product_mapping = (
            product_mappings[
                product_key
            ]
        )

        quote_product_id = add_quote_product(
            cursor,
            QuoteProductRecord(
                quote_version_id=(
                    quote_version_id
                ),
                product_id=(
                    product_ids[
                        product_key
                    ]
                ),
                product_variant_id=(
                    variant_ids[
                        product_mapping.variant
                    ]
                ),
                config_json=(
                    product_mapping.config_json
                ),
                config_schema_version=(
                    "1.0"
                ),
                config_hash=(
                    product_mapping.config_hash
                ),
            ),
        )

        quote_product_ids[
            product_key
        ] = quote_product_id

        product_category_ids = {}

        for mapping in (
            category_mappings[
                product_key
            ]
        ):
            scheme_category_id = (
                scheme_category_ids.get(
                    mapping.category_number
                )
            )

            if scheme_category_id is None:
                raise KeyError(
                    "No shared scheme category "
                    f"for category "
                    f"{mapping.category_number}"
                )

            category_config_id = (
                add_category_config(
                    cursor,
                    CategoryConfigRecord(
                        quote_product_id=(
                            quote_product_id
                        ),
                        scheme_category_id=(
                            scheme_category_id
                        ),
                        member_type_code=(
                            mapping.member_type_code
                        ),
                        benefit_type_code=(
                            mapping.benefit_type_code
                        ),
                        config_json=(
                            mapping.config_json
                        ),
                        config_schema_version=(
                            "1.0"
                        ),
                        config_hash=(
                            mapping.config_hash
                        ),
                    ),
                )
            )

            product_category_ids[
                mapping.category_number
            ] = category_config_id

        category_config_ids[
            product_key
        ] = product_category_ids
    return QuoteProductGraph(
        quote_version_id=str(
            quote_version_id
        ),
        quote_product_ids=(
            quote_product_ids
        ),
        category_config_ids=(
            category_config_ids
        ),
        scheme_category_ids=(
            scheme_category_ids
        ),
    )


def establish_quote_product_graph(
    connection_string: str,
    *,
    ctr,
    quote_version_id: UUID | str,
) -> QuoteProductGraph:
    """Create the product/category graph for an existing quote version.

    The function does not create case, scheme, quote, or quote-version rows.
    All graph rows are committed atomically.
    """
    if not connection_string.strip():
        raise ValueError(
            "connection_string must not be empty"
        )

    active_products = tuple(
        dict.fromkeys(
            getattr(
                ctr,
                "active_products",
                (),
            )
        )
    )

    if not active_products:
        raise ValueError(
            "CTR has no active products"
        )

    product_mappings = {
        product_key: map_product_config(
            ctr,
            product_key,
        )
        for product_key in active_products
    }

    category_mappings = {
        product_key: map_category_configs(
            ctr,
            product_key,
        )
        for product_key in active_products
    }

    category_definitions = (
        _build_category_definitions(
            category_mappings
        )
    )

    with connect_transaction(
        connection_string
    ) as connection:
        return _establish_quote_product_graph_cursor(
            connection.cursor(),
            ctr=ctr,
            quote_version_id=quote_version_id,
        )


def build_persistence_context(
    *,
    graph: QuoteProductGraph,
    versions: RunVersions,
    source_objects: Mapping[str, StoredObject],
    batch_slot: int = 1,
    requested_by: UUID | str | None = None,
    workbench_version: str | None = None,
    correlation_id: UUID | str | None = None,
) -> PricingPersistenceContext:
    """Combine an established graph with execution metadata."""
    return PricingPersistenceContext(
        versions=versions,
        quote_version_id=(
            graph.quote_version_id
        ),
        quote_product_ids=(
            graph.quote_product_ids
        ),
        category_config_ids=(
            graph.category_config_ids
        ),
        source_objects=source_objects,
        batch_slot=batch_slot,
        requested_by=requested_by,
        workbench_version=workbench_version,
        correlation_id=correlation_id,
    )



@dataclass(frozen=True, slots=True)
class PricingPersistencePlan:
    """Complete caller-supplied metadata for one priced quote."""

    identity: PricingQuoteIdentity
    versions: RunVersions
    source_objects: Mapping[str, StoredObject]
    batch_slot: int = 1
    requested_by: UUID | str | None = None
    allocator_staff_id: UUID | str | None = None
    doer_staff_id: UUID | str | None = None
    checker_staff_id: UUID | str | None = None
    workbench_version: str | None = None
    correlation_id: UUID | str | None = None

    def __post_init__(self) -> None:
        if not 1 <= self.batch_slot <= 6:
            raise ValueError(
                "batch_slot must be between 1 and 6"
            )

        if not self.source_objects:
            raise ValueError(
                "source_objects must not be empty"
            )


@dataclass(frozen=True, slots=True)
class PersistedPricedQuote:
    """Identifiers returned by the complete persistence composition."""

    parent_graph: QuoteParentGraph
    product_graph: QuoteProductGraph
    execution: PricingExecutionResult


def persist_priced_quote(
    connection_string: str,
    *,
    ctr,
    all_results: Mapping[str, pl.DataFrame],
    plan: PricingPersistencePlan,
) -> PersistedPricedQuote:
    """Persist one already-priced quote through the complete production graph.

    The caller owns business identity, version resolution and source-object
    provenance. This function performs no pricing and invents no metadata.
    """
    if not connection_string.strip():
        raise ValueError(
            "connection_string must not be empty"
        )

    if not all_results:
        raise ValueError(
            "all_results must not be empty"
        )

    calculation_date = getattr(
        ctr.scheme,
        "calculation_date",
        None,
    )

    if not isinstance(calculation_date, date):
        raise ValueError(
            "CTR calculation_date must be a date"
        )

    commencement_date = getattr(
        ctr.scheme,
        "commencement_date",
        None,
    )

    if (
        commencement_date is not None
        and not isinstance(
            commencement_date,
            date,
        )
    ):
        raise ValueError(
            "CTR commencement_date must be a date or None"
        )


    with connect_transaction(
        connection_string
    ) as connection:
        cursor = connection.cursor()

        parent_graph = (
            _establish_quote_parent_graph_cursor(
                cursor,
                identity=plan.identity,
                calculation_date=(
                    calculation_date
                ),
                commencement_date=(
                    commencement_date
                ),
                allocator_staff_id=(
                    plan.allocator_staff_id
                ),
                doer_staff_id=(
                    plan.doer_staff_id
                ),
                checker_staff_id=(
                    plan.checker_staff_id
                ),
                created_by=(
                    plan.requested_by
                ),
            )
        )

        product_graph = (
            _establish_quote_product_graph_cursor(
                cursor,
                ctr=ctr,
                quote_version_id=(
                    parent_graph.quote_version_id
                ),
            )
        )

        context = build_persistence_context(
            graph=product_graph,
            versions=plan.versions,
            source_objects=(
                plan.source_objects
            ),
            batch_slot=plan.batch_slot,
            requested_by=(
                plan.requested_by
            ),
            workbench_version=(
                plan.workbench_version
            ),
            correlation_id=(
                plan.correlation_id
            ),
        )

        request = prepare_pricing_execution(
            ctr=ctr,
            all_results=all_results,
            versions=context.versions,
            quote_version_id=(
                context.quote_version_id
            ),
            quote_product_ids=(
                context.quote_product_ids
            ),
            category_config_ids=(
                context.category_config_ids
            ),
            source_objects=(
                context.source_objects
            ),
            batch_slot=context.batch_slot,
            requested_by=(
                context.requested_by
            ),
            workbench_version=(
                context.workbench_version
            ),
            correlation_id=(
                context.correlation_id
            ),
        )

        execution = (
            persist_pricing_execution_cursor(
                cursor,
                request,
            )
        )

    return PersistedPricedQuote(
        parent_graph=parent_graph,
        product_graph=product_graph,
        execution=execution,
    )

def persist_completed_pricing(
    connection_string: str,
    *,
    ctr,
    all_results: Mapping[str, pl.DataFrame],
    context: PricingPersistenceContext,
) -> PricingExecutionResult:
    """Persist one already-priced quote through the atomic SQL service.

    This function performs no pricing and does not create the quote dependency
    graph. The caller supplies immutable version, quote-product, category and
    source-object metadata created for the quote.
    """
    if not connection_string.strip():
        raise ValueError(
            "connection_string must not be empty"
        )

    if not all_results:
        raise ValueError(
            "all_results must not be empty"
        )

    request = prepare_pricing_execution(
        ctr=ctr,
        all_results=all_results,
        versions=context.versions,
        quote_version_id=context.quote_version_id,
        quote_product_ids=context.quote_product_ids,
        category_config_ids=context.category_config_ids,
        source_objects=context.source_objects,
        batch_slot=context.batch_slot,
        requested_by=context.requested_by,
        workbench_version=context.workbench_version,
        correlation_id=context.correlation_id,
    )

    return persist_pricing_execution(
        connection_string,
        request,
    )
