from __future__ import annotations

from typing import Any, Literal

from pydantic import BaseModel, ConfigDict, Field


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
