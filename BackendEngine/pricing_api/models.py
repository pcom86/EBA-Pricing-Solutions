from __future__ import annotations

from datetime import date, datetime
from decimal import Decimal
from enum import IntEnum
from typing import Any, Literal
from uuid import UUID

from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel


class ProductInfo(BaseModel):
    key: str
    display_name: str
    rating_type: str
    member_source: str
    cover_column: str


class ProductsResponse(BaseModel):
    products: list[ProductInfo]


class SnapshotInfo(BaseModel):
    versions: list[str]
    default: str | None


class SnapshotsResponse(BaseModel):
    basis: SnapshotInfo
    assumptions: SnapshotInfo


class ValidateRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")

    input_name: str | None = None
    upload_id: str | None = None
    basis_version: str | None = None
    assumption_version: str | None = None


class ValidateResponse(BaseModel):
    valid: bool
    input_name: str
    active_products: list[str] = Field(default_factory=list)
    warnings: list[str] = Field(default_factory=list)
    errors: list[str] = Field(default_factory=list)
    basis_version: str = ""
    assumption_version: str = ""


class UploadResponse(BaseModel):
    upload_id: str
    input_name: str
    size_bytes: int


class JobRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")

    kind: Literal["pricing"] = "pricing"
    input_name: str | None = None
    upload_id: str | None = None
    basis_version: str | None = None
    assumption_version: str | None = None
    idempotency_key: str | None = None


class JobError(BaseModel):
    code: str
    message: str


class JobSubmitted(BaseModel):
    job_id: str
    status: str


class JobStatus(BaseModel):
    id: str
    status: Literal["queued", "running", "succeeded", "failed"]
    phase: str | None = None
    result_id: str | None = None
    error: JobError | None = None


class ProductSummaryRow(BaseModel):
    product: str
    members: int
    covered_members: int
    total_annual_premium: float
    total_cover: float
    average_premium: float


class QuoteSummary(BaseModel):
    result_id: str
    scheme_name: str
    quote_number: str
    calculation_date: str
    active_products: list[str]
    aggregates: dict[str, float]
    warnings: list[str]
    timings: dict[str, float]
    basis_version: str
    assumption_version: str
    products: list[ProductSummaryRow]


class MembersPage(BaseModel):
    result_id: str
    product: str
    offset: int
    limit: int
    total: int
    columns: list[str]
    rows: list[dict[str, Any]]


class AutosaveSaveRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")

    workspace_id: UUID
    expected_version: int | None = Field(default=None, ge=1)
    snapshot_base64: str = Field(min_length=4, max_length=89_478_488)


class AutosaveReleaseRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")

    version: int = Field(ge=1)


class LegacyAutosaveImportRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")

    workspace_id: UUID
    version: int = Field(ge=1)
    saved_at_ticks: int = Field(gt=0)
    lease_until_ticks: int = Field(gt=0)
    snapshot_base64: str = Field(min_length=4, max_length=89_478_488)


class AutosaveMetadataResponse(BaseModel):
    workspace_id: UUID
    version: int
    saved_at: datetime


class AutosaveSnapshotResponse(AutosaveMetadataResponse):
    snapshot_base64: str


class AutosaveListResponse(BaseModel):
    autosaves: list[AutosaveMetadataResponse]


class LegacyAutosaveImportResponse(BaseModel):
    imported: bool


class AutosaveMigrationResponse(BaseModel):
    completed: bool


class SchemeReferenceOption(BaseModel):
    id: UUID
    list: str
    value: str
    display_order: int
    is_active: bool
    concurrency_token: str


class SchemeReferenceVersion(BaseModel):
    version: int
    published_at: datetime
    published_by: str
    change_reason: str | None


class SchemeReferenceOptionsResponse(BaseModel):
    quote_types: list[SchemeReferenceOption]
    quote_groups: list[SchemeReferenceOption]
    quote_numbers: list[int]
    intermediaries: list[SchemeReferenceOption]
    branches: list[SchemeReferenceOption]
    commission_scales: list[SchemeReferenceOption]
    premium_frequencies: list[SchemeReferenceOption]
    fee_structures: list[SchemeReferenceOption]
    industries: list[SchemeReferenceOption]
    regions: list[SchemeReferenceOption]
    salary_definitions: list[SchemeReferenceOption]
    effective_data_minimum_date: date
    calculation_minimum_date: date
    commencement_minimum_date: date
    version: SchemeReferenceVersion


class SchemeCommissionBand(BaseModel):
    id: UUID
    commission_scale: str
    intermediary: str
    band_number: int
    rate: Decimal
    threshold: Decimal | None
    is_active: bool
    concurrency_token: str


class SchemeReferenceListCode(IntEnum):
    QUOTE_TYPE = 0
    QUOTE_GROUP = 1
    QUOTE_NUMBER = 2
    INTERMEDIARY = 3
    BRANCH = 4
    COMMISSION_SCALE = 5
    PREMIUM_FREQUENCY = 6
    FEE_STRUCTURE = 7
    PRIMARY_INDUSTRY = 8
    REGION = 9
    SALARY_DEFINITION = 10


class SchemeReferenceImportOption(BaseModel):
    model_config = ConfigDict(
        alias_generator=to_camel,
        populate_by_name=True,
        extra="forbid",
    )

    list: SchemeReferenceListCode
    value: str = Field(min_length=1, max_length=250)
    normalized_value: str = Field(min_length=1, max_length=250)
    display_order: int = Field(ge=0)


class SchemeReferenceImportAssignment(BaseModel):
    model_config = ConfigDict(
        alias_generator=to_camel,
        populate_by_name=True,
        extra="forbid",
    )

    role: str = Field(min_length=1, max_length=20)
    normalized_role: str = Field(min_length=1, max_length=20)
    quote_type: str = Field(min_length=1, max_length=100)
    normalized_quote_type: str = Field(min_length=1, max_length=100)
    name: str = Field(min_length=1, max_length=200)
    normalized_name: str = Field(min_length=1, max_length=200)
    display_order: int = Field(ge=0)


class SchemeReferenceImportSecondaryIndustry(BaseModel):
    model_config = ConfigDict(
        alias_generator=to_camel,
        populate_by_name=True,
        extra="forbid",
    )

    primary_industry: str = Field(min_length=1, max_length=250)
    normalized_primary_industry: str = Field(min_length=1, max_length=250)
    value: str = Field(min_length=1, max_length=250)
    normalized_value: str = Field(min_length=1, max_length=250)
    display_order: int = Field(ge=0)


class SchemeReferenceImportCommissionBand(BaseModel):
    model_config = ConfigDict(
        alias_generator=to_camel,
        populate_by_name=True,
        extra="forbid",
    )

    commission_scale: str = Field(min_length=1, max_length=100)
    normalized_commission_scale: str = Field(min_length=1, max_length=100)
    intermediary: str = Field(min_length=1, max_length=100)
    normalized_intermediary: str = Field(min_length=1, max_length=100)
    band_number: int = Field(ge=1)
    rate: Decimal
    threshold: Decimal | None


class SchemeReferenceImportSnapshot(BaseModel):
    model_config = ConfigDict(
        alias_generator=to_camel,
        populate_by_name=True,
        extra="forbid",
    )

    source_type: str = Field(min_length=1, max_length=50)
    source_name: str = Field(min_length=1, max_length=260)
    source_schema_version: int = Field(ge=1)
    effective_data_minimum_date: date
    calculation_minimum_date: date
    commencement_minimum_date: date
    options: list[SchemeReferenceImportOption] = Field(max_length=10000)
    doer_checker_assignments: list[SchemeReferenceImportAssignment] = Field(
        max_length=10000
    )
    secondary_industries: list[SchemeReferenceImportSecondaryIndustry] = Field(
        max_length=10000
    )
    commission_bands: list[SchemeReferenceImportCommissionBand] = Field(
        max_length=10000
    )


class SchemeReferenceImportRequest(BaseModel):
    model_config = ConfigDict(
        alias_generator=to_camel,
        populate_by_name=True,
        extra="forbid",
    )

    snapshot: SchemeReferenceImportSnapshot
    source_checksum: str = Field(pattern=r"^[0-9a-f]{64}$")
    actor_id: str = Field(min_length=1, max_length=200)
    change_reason: str = Field(min_length=1, max_length=1000)


class SchemeReferenceImportResponse(BaseModel):
    outcome: Literal["Published", "AlreadyPublished"]
    version: int
    source_checksum: str
