# FastAPI Integration Plan — Blazor Frontend as Sole Client

> **Implementation status** (see repo history for details):
> - **Done:** Phase 1 service layer (`pricing_engine/pricing_service.py`,
>   `pricing_engine/result_summary.py`); Phase 2 skeleton
>   (`pricing_api/` package — health, snapshots, products, uploads,
>   validate); Phase 3 core (in-process `JobStore`, `POST/GET /jobs`,
>   `GET /quotes/{id}`, `GET /quotes/{id}/members`); Dockerfile `api`
>   target + `pricing-api` compose service; Phase 4 typed client
>   (`TenderTool.Infrastructure/PricingApi/` — `IPricingApiClient` +
>   `PricingApi:BaseUrl` config, hand-written rather than Kiota) and the
>   boundary test (`FrontendBoundaryTests`).
> - **Not done:** Phase 0 sign-offs (security model, engagement lead);
>   previews/reprices, saved-quotes, artifacts endpoints; durable job
>   store/PostgreSQL; Blazor *pages* consuming `IPricingApiClient`
>   (client exists but no component calls it yet); PySide6 GUI cutover
>   decision; auth + deployment hardening.

**Status:** draft plan, not an approved architecture. Requires engagement-lead
and security-lead sign-off on the marked decision points before implementation.

**Sources:** `BackendEngine/pricing_engine/FASTAPI_API_PLAN.md` (existing plan),
`fastapi_migration_audit.md` (boundary audit, 2026-12-04), current code at
`d0739e5`.

## Goal

`Frontend/BlazorTenderTool` (C#) becomes the **only** client of the GAP pricing
engine, reaching it exclusively over HTTP through a FastAPI service hosted in
`BackendEngine`. The Blazor app never imports engine code, opens engine files,
reads engine databases, or computes prices itself — every data flow crosses the
API boundary as a typed DTO or an authorized artifact.

## Boundary rules (acceptance criteria for "frontend only communicates via FastAPI")

1. The Blazor solution configures **one** API base address
   (`Api:BaseUrl` in `appsettings.json`); all engine access goes through a single
   generated/typed `IPricingApiClient`.
2. Blazor code contains **no** `Npgsql`/`SqlClient`/ODBC connections to engine
   stores, no file paths into snapshot/report directories, and no Python interop.
   Enforce with an architecture test in `TenderTool.Tests` that fails if the Web
   or Application layer references a DB driver or engine storage.
3. The API never accepts a client-supplied filesystem path; inputs are uploads
   or opaque object/result IDs.
4. Pricing, summaries, previews, reports and persistence run server-side.
   Blazor keeps presentation, validation feedback and workflow state only.
5. Any pricing logic currently duplicated in C#
   (`TenderTool.Domain/Products/*`, calculators) is ported behind the API or
   removed; two implementations of the same rule are not allowed to coexist.

## Target architecture

```
BlazorTenderTool (C#)  --HTTP/JSON-->  FastAPI (/api/v1)  -->  pricing_service
                                                            -->  preview_service
                                                            -->  report_service
                                                            -->  job worker (durable)
                                                            -->  snapshot registry
                                                            -->  artifact store
                                                            -->  PostgreSQL (Phase 4)
```

## Phase 0 — Decisions and contract (no code yet)

- [ ] Confirm with the engagement lead: Blazor is the sole client; the PySide6
      GUI is optional/transition only (audit recommendation, not yet approved).
- [ ] Confirm deployment target stays Linux/AWS per `FASTAPI_API_PLAN.md`.
- [ ] Security sign-off: authentication scheme, per-quote/artifact
      authorization, PII handling, upload limits.
- [ ] **Approve the API contract before implementation:** extend the audit's
      illustrative Pydantic draft into a complete `QuoteRequest` (all
      `SchemeRecord` fields, per-product member-sheet requirements from
      `products_registry`, `active_products` order, explicit
      `assumption_version` + `basis_version`).
- [ ] Decide numeric policy (decimal-as-string vs float) and date/null
      conventions — must be identical to engine float behaviour until approved.
- [ ] Decide job infrastructure: in-process worker (dev) vs durable queue
      (production); initial state store (SQLite → PostgreSQL).
- [ ] Freeze the golden oracle: `tests/test_golden_pricing_baseline.py` +
      `pricing_engine/_verification/baseline_compare.py` — fix the comparator's
      shape/null/zero handling before trusting its boolean.

**Exit:** signed-off OpenAPI contract + decision log. Blazor team can already
build the typed client against the published contract.

## Phase 1 — Extract the headless service layer (no HTTP yet)

Move GUI-owned logic into engine-side services **unchanged** — this is where
most correctness risk lives (audit M1–M13):

| New module (proposed) | Extracts | Preserve |
| --- | --- | --- |
| `pricing_engine/pricing_service.py` | `quote_runner._price_loaded_ctr` orchestration | active-only aggregation, `1.075` constant, `build_context` + `price_all_products` order |
| `pricing_engine/result_summary.py` | `single_quote_view.build_product_summary_df`, `batch_detail_dialog.build_batch_product_summary_df` | the two *different* denominators — do not deduplicate blindly |
| `reporting/preview_service.py` | split / express-over-GLA / priced-margin / rate-basis previews | preview ≠ reprice; per-handler initial-state semantics |
| `pricing_engine/override_rules.py` | `po_view.is_priced_margin_editable`, education mapping | editability ≠ pricing eligibility |
| `reporting/report_service.py` | `save_report` publication/naming/staging | separate report-publication and DB-outcome states |
| `pricing_engine/quote_repository.py` | `list_db_schemes`, `price_quote_from_db` | deferred to Phase 4 (PostgreSQL) |
| `pricing_engine/input_validation.py` | `file_access` path/batch validation | becomes upload/manifest validation, not paths |
| snapshot registry | `load_shared_snapshots`, `get_basis`, `get_assumptions`, `select_snapshot` | explicit version pinning; load once per process |

**Exit:** both a thin in-process caller and the existing GUI call the same
services; golden + override parity tests pass with zero behavior change.

## Phase 2 — FastAPI skeleton

New package `BackendEngine/pricing_api/` (keeps API code separate from the
engine core):

- `pricing_api/app.py` — `create_app()`, lifespan: load settings + approved
  snapshots once, register snapshot registry, dispose executors on shutdown.
- `pricing_api/models/` — the approved Pydantic contract.
- `pricing_api/routes/` — health, metadata, validation, jobs, quotes, artifacts.
- `pricing_api/errors.py` — `{ "error": { "code", "message", "details" } }` per
  `AI-GUIDELINES.md` §IX; codes: `INVALID_INPUT`, `SNAPSHOT_NOT_FOUND`,
  `PRICING_FAILED`, `REPORT_FAILED`, `PERSISTENCE_FAILED`, `ARTIFACT_NOT_FOUND`.
  Never return tracebacks, raw SQL, paths or secrets.

Endpoints (all under `/api/v1` except health):

| Endpoint | Phase |
| --- | --- |
| `GET /health/live`, `/health/ready` | 2 |
| `GET /api/v1/assumptions`, `/bases`, `/products` (+ override capabilities) | 2 |
| `POST /api/v1/quotes/validate` | 2 |
| `POST /api/v1/jobs`, `GET /api/v1/jobs/{id}`, `GET /api/v1/jobs/{id}/artifacts` | 3 |
| `GET /api/v1/quotes/{result_id}`, `.../members` (paginated) | 3 |
| `POST /api/v1/quotes/{result_id}/previews` | 3 |
| `GET /api/v1/artifacts/{id}` (authorized download) | 3 |
| `POST /api/v1/quotes/{result_id}/reprices` | 4 |
| `GET /api/v1/saved-quotes`, `.../reprices` | 4 (after PostgreSQL) |

Dev run: `uvicorn pricing_api.app:create_app --factory` inside `BackendEngine/`;
add a `pricing-api` service to `BackendEngine/compose.yaml` for the container
target. Add `fastapi` + `uvicorn` to requirements — the only new runtime deps.

## Phase 3 — Jobs, results, artifacts

- Durable job store (start SQLite, swap to PostgreSQL in Phase 4); states:
  `queued → running → succeeded/failed`; no `cancelled` claim until workers
  actually support cancellation.
- Idempotency key on `POST /jobs`; bounded worker pool (benchmark
  threads-vs-processes — Polars may release the GIL).
- Result repository: stable `result_id`; member detail paginated, large frames
  only via artifacts (parquet/Arrow).
- Preview endpoint applies `preview_service` to a stored result — **no reprice**.
- Artifacts: server-generated XLSX/parquet/HTML via `report_service`, opaque
  IDs, authorized download URLs; retention + cleanup policy.

**Exit:** Blazor can validate, submit, poll, read summaries and download a
report end-to-end; golden parity via API job == in-process result.

## Phase 4 — Blazor client integration

- Generate the typed client from the published OpenAPI spec — **Kiota** (or
  NSwag) into `TenderTool.Infrastructure/Api/`; wrap it in `IPricingApiClient`
  registered with a single `HttpClient` factory binding `Api:BaseUrl`.
- Map Blazor scheme/member capture (census import, benefit editors) onto
  `QuoteRequest`; keep client-side field validation, but server `validate`
  is authoritative.
- Replace in-app calculation/preview calls with `POST /previews`; show job
  progress via `GET /jobs/{id}` polling (SignalR/SSE is a later enhancement).
- Grids: render from `QuoteSummary`/member DTOs; re-implement the GUI's
  literal case-insensitive filter and null-last sort client-side if exact
  parity is required.
- PostgreSQL: port `db_loader` + `persistence/` SQL Server code (bracket
  quoting, `OUTPUT INSERTED`, `fast_executemany`, pyodbc) to a repository over
  asyncpg/SQLAlchemy; migrations; then enable `saved-quotes` + reprice.

**Exit:** architecture test green (Blazor touches nothing but the API); every
current Blazor workflow completes over HTTP.

## Phase 5 — Security, deployment, cutover

- AuthN/Z approved by security lead; per-job/artifact authorization; audit
  logging; quotas.
- Containerize the API for Linux/AWS; secrets via managed config; readiness
  gated on snapshot versions.
- PySide6 GUI: keep as transition client against `pricing_service` in-process,
  verify parity, retire only with stakeholder approval.

## Verification strategy

- Oracle: approved golden CTR(s) through GUI `price_quote` and the API job;
  compare product order, member/category identity, schema, values (approved
  tolerance), aggregates, warnings, snapshot IDs, CB/PO previews, report bytes.
- Exercise all four override types, empty/zero inputs, alternate member roles,
  batch failure isolation, concurrent jobs, restart recovery.
- Contract tests: generated C# client vs live schema (nullable, decimal, dates,
  pagination) in CI — this is the check that keeps the boundary honest.

## Key risks

- **CTR input contract** is the top blocker: a rich `CTRBundle` can't be reduced
  to a few JSON fields; the Blazor census/benefit capture must produce the full
  member-sheet + category payload.
- **Preview vs reprice** semantics differ per handler and don't accumulate —
  keep them separate until actuarial approval.
- **Two orchestration paths** (single vs batch) have different completion and
  naming semantics; unify behind one job contract without changing what
  "success" means.
- **SQL Server → PostgreSQL** is a real port, not a connection-string change.
