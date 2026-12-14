# API & Service Communication Contracts

The application exposes a loopback FastAPI REST API used by the server-side Blazor UI for pricing, autosaves, and Scheme reference data. Calls are synchronous HTTP except pricing, which is submitted as an in-process background job and polled.

## Service Catalog

| Service | Port | Category | Purpose |
|---|---:|---|---|
| GAP Pricing API (`BackendEngine/pricing_api`) | 8000 in the local Uvicorn command | API Layer / Business | Uploads and validates CTR files, runs pricing jobs, serves results and Parquet references, and owns autosave and Scheme reference API operations. |
| Tender Tool Web (`TenderTool.Web`) | 5160 by default | API Client / UI | Trusted-local-user interactive Blazor Server application; calls FastAPI from server-side .NET code. |
| Tender Tool Reference Bootstrap (`TenderTool.ReferenceBootstrap`) | None | Maintenance tool | One-shot .NET command-line utility that creates and initializes a new Scheme reference SQLite database. |

The .NET solution also contains Domain, Application, Infrastructure, StateGraph, and Tests projects. These are embedded libraries or tooling, not independently listening services. No Docker Compose service definitions were found.

## API Endpoints Inventory

| Service | Method | Path | Request Type | Response Type |
|---|---|---|---|---|
| FastAPI | GET | `/` | None | 307 redirect to `/docs` |
| FastAPI | GET | `/health/live` | None | `status` |
| FastAPI | GET | `/health/ready` | None | `ready`, resolved basis and assumption versions |
| FastAPI | GET | `/api/v1/scheme-reference/options` | None | `SchemeReferenceOptionsResponse` |
| FastAPI | GET | `/api/v1/scheme-reference/assignments` | Query: `role`, `quote_type` | List of names |
| FastAPI | GET | `/api/v1/scheme-reference/secondary-industries` | Query: `primary_industry` | List of names |
| FastAPI | GET | `/api/v1/scheme-reference/commission-bands` | Query: `commission_scale`, `intermediary` | List of `SchemeCommissionBand` |
| FastAPI | POST | `/api/v1/scheme-reference/import` | `SchemeReferenceImportRequest` | `SchemeReferenceImportResponse` |
| FastAPI | GET | `/api/v1/snapshots` | None | `SnapshotsResponse` |
| FastAPI | GET | `/api/v1/reference/datasets` | None | Map of reference groups to file names |
| FastAPI | GET | `/api/v1/reference/{group}/{name}` | Path parameters | Parquet file download |
| FastAPI | GET | `/api/v1/products` | None | `ProductsResponse` |
| FastAPI | POST | `/api/v1/uploads` | Multipart `file` | `UploadResponse` (201) |
| FastAPI | POST | `/api/v1/quotes/validate` | `ValidateRequest` | `ValidateResponse` |
| FastAPI | POST | `/api/v1/jobs` | `JobRequest` | `JobSubmitted` (202) |
| FastAPI | GET | `/api/v1/jobs/{job_id}` | Path parameter | `JobStatus` |
| FastAPI | GET | `/api/v1/quotes/{result_id}` | Path parameter | `QuoteSummary` |
| FastAPI | GET | `/api/v1/quotes/{result_id}/members` | Query: `product`, `offset`, `limit` | `MembersPage` |
| FastAPI | POST | `/api/v1/autosaves` | `AutosaveSaveRequest` | `AutosaveMetadataResponse` |
| FastAPI | GET | `/api/v1/autosaves/recoverable` | None | `AutosaveListResponse` |
| FastAPI | GET | `/api/v1/autosaves/{workspace_id}` | Query: `version` | `AutosaveSnapshotResponse` |
| FastAPI | DELETE | `/api/v1/autosaves/{workspace_id}` | Query: `version` | 204 |
| FastAPI | POST | `/api/v1/autosaves/{workspace_id}/release` | `AutosaveReleaseRequest` | 204 |
| FastAPI | POST | `/api/v1/autosaves/legacy/import` | `LegacyAutosaveImportRequest` | `LegacyAutosaveImportResponse` |
| FastAPI | GET | `/api/v1/autosaves/legacy-migrations/{source_fingerprint}` | Path parameter | `AutosaveMigrationResponse` |
| FastAPI | POST | `/api/v1/autosaves/legacy-migrations/{source_fingerprint}/complete` | Path parameter | 204 |

API routes are versioned in the URL under `/api/v1`; there is no header or query-string versioning scheme. API errors use a shared JSON error envelope.

## Management & Observability Endpoints

| Service | Endpoint | Custom Metrics |
|---|---|---|
| FastAPI | `GET /health/live` | None |
| FastAPI | `GET /health/ready` | None |
| FastAPI | `GET /docs`, `GET /openapi.json`, `GET /redoc` | None |
| FastAPI | `GET /` redirects to `/docs` | None |
| Blazor Web | No health-check or metrics endpoint configured | None |

Readiness checks basis and assumption snapshot resolution; Scheme reference database readiness is checked when its endpoints are called. No custom metric registration or metrics export was found.

## DTOs & Contracts

FastAPI request and response models are Pydantic models in `pricing_api.models`. They include `ValidateRequest`, `JobRequest`, `AutosaveSaveRequest`, `AutosaveReleaseRequest`, `LegacyAutosaveImportRequest`, `SchemeReferenceImportRequest`, and their corresponding response types. Scheme import is represented by `SchemeReferenceImportSnapshot` and its option, assignment, secondary-industry, and commission-band item models. Quote responses use `QuoteSummary`, `ProductSummaryRow`, and `MembersPage`; the member rows are dynamic dictionaries.

The Blazor Infrastructure project mirrors API contracts with C# records in `PricingApiContracts.cs`; Scheme reads are mapped into the Application-level `SchemeReferenceOptions`, `ReferenceOption`, and `CommissionBand` contracts. C# records are immutable. Pydantic request/response models are not configured as frozen. There is no API gateway aggregation DTO: Blazor calls FastAPI directly, and FastAPI calls the pricing engine in-process. JSON uses Pydantic serialization on the API and `System.Text.Json` on the .NET client. No protobuf or GraphQL contracts were found.

## Communication Patterns

- Blazor uses a typed `HttpClient` to make synchronous REST calls to the configured `PricingApi:BaseUrl`; the normal local address is HTTP loopback. Scheme lookup and import requests are server-to-server calls, not browser-to-API calls.
- The API submits pricing work to an in-process `ThreadPoolExecutor`, returns a job identifier, and exposes status for polling. There is no message broker or external downstream pricing service.
- The .NET client polls jobs every 500 ms by default and has a 120-second HTTP timeout by default. No retry policy, circuit breaker, bulkhead, or client-side load balancing is configured.
- Service discovery is not configured; Blazor uses a static configured API base URL. FastAPI must be started before Blazor because startup loads API-backed references and performs autosave migration.
- FastAPI uses in-process job/result state, an API-owned SQLite autosave store, a shared Scheme-reference SQLite file selected by `TENDERTOOL_REFERENCE_DB`, and configured local Parquet snapshots/reference files. Scheme reference read/import routes are loopback-only and reject non-loopback browser origins.
- Authentication, authorization, and TLS are not configured. The intended operating mode is trusted local use with the API bound to loopback; HTTP is used locally. CORS is configured broadly, so the loopback binding and route-level local checks are important and this is not a shared-server deployment.

## Service Technology Matrix

| Service | Web | Data Access | Discovery | Gateway | Health | Cache | Metrics |
|---|---|---|---|---|---|---|---|
| GAP Pricing API | FastAPI / Pydantic | SQLite for autosaves and Scheme references; local Parquet files; in-memory jobs | None | None | `/health/live`, `/health/ready` | No API response cache identified | None |
| Tender Tool Web | ASP.NET Core .NET 8, Blazor Interactive Server | Typed FastAPI client for backend reference/pricing/autosave operations; local file workflows remain in Blazor | Static `PricingApi:BaseUrl` | None | None configured | None identified | None |
| Reference Bootstrap | .NET 8 console | EF Core SQLite | Not applicable | None | Not applicable | None | None |

## Service Communication Sequence

<!-- mermaid-checked: every participant uses `participant Id as "Label"`, no \n in aliases/messages/notes, every alt/opt/loop closed by end, no `:` inside any alias -->
```mermaid
sequenceDiagram
    participant Blazor as "Blazor Server UI"
    participant Client as "Typed HTTP Client"
    participant API as "FastAPI"
    participant RefDB as "Scheme SQLite"
    participant Engine as "Pricing Engine"

    Blazor->>Client: Load Scheme editor
    Client->>API: GET scheme reference options
    alt Reference database available
        API->>RefDB: Read options settings and published version
        RefDB-->>API: Reference records
        API-->>Client: SchemeReferenceOptionsResponse
        Client-->>Blazor: Map Application reference contracts
    else Reference database unavailable
        API-->>Client: 503 reference data unavailable
        Client-->>Blazor: Explicit API error
    end
    opt Dependent Scheme lookup
        Client->>API: GET assignments industries or commission bands
        API->>RefDB: Filter active reference records
        RefDB-->>API: Matching records
        API-->>Client: Lookup response
        Client-->>Blazor: Lookup values
    end
    Blazor->>Client: POST pricing job
    Client->>API: JobRequest
    API-)Engine: Start background pricing work
    API-->>Client: JobSubmitted with job id
    loop Poll job status
        Client->>API: GET job status
        API-->>Client: JobStatus
    end
    alt Pricing job succeeded
        Client->>API: GET quote summary
        API-->>Client: QuoteSummary
    else Pricing job failed
        Client->>API: GET job status
        API-->>Client: JobStatus with error
    end
    opt Approved initial reference import
        Client->>API: POST validated snapshot and provenance
        API->>RefDB: Begin transaction and write rows version audit
        RefDB-->>API: Commit or rollback
        API-->>Client: Import outcome
    end
```
