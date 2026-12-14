# Tender Tool Blazor developer handover

Functional handover baseline: d560fa1

## Status and scope

The functional migration is complete at the baseline. The Python/PySide6
application remains the behavioural reference except for documented owner
decisions. Executable closure covers 15 canonical products, 6 variants and
516/516 product keys; all eight semantic branches pass with zero unexplained
save/load, autosave, copy, port or lineage differences. The baseline had
1,201 .NET tests and 192 Python tests. The release-readiness changes have
1,204 passing .NET tests and 192 passing Python tests. These results do not
establish pixel-perfect visual equivalence.

This is a **trusted single-local-user** application, not an authenticated
multi-user web service. See [release readiness](TENDER_TOOL_RELEASE_READINESS.md)
for actual verification and follow-ups.

## Architecture

- `dotnet\TenderTool.Domain`: domain state, rules and calculations.
- `dotnet\TenderTool.Application`: workflows, contracts and orchestration.
- `dotnet\TenderTool.Infrastructure`: API clients, local persistence and import tooling.
- `dotnet\TenderTool.Web`: interactive-server Blazor UI and loopback host.
- `dotnet\TenderTool.ReferenceBootstrap`: explicit Scheme database bootstrap.
- `dotnet\TenderTool.StateGraph`: persistence evidence tooling used by tests.
- `dotnet\TenderTool.Tests`: xUnit tests across these layers. `core`, `rules`,
  `products`, `benefits`, `calculators`, `dataio`, `ui` and `tests` contain the
  Python reference and its tests.

The solution targets .NET 8, enables nullable references and uses EF Core
SQLite 8.0.12 and Parquet.Net 6.1.0 in Infrastructure. Tests use xUnit 2.5.3
and Microsoft.NET.Test.Sdk 17.8.0. Debug and Release are both supported build
configurations; StateGraph is explicitly in the solution so Release tests
reference its Release output. Standard SDK analyzers are in effect; there is
also a repository changed-code standards gate.

## Setup and run from a Windows checkout

Prerequisites: .NET 8 SDK, Python 3.10 with the dependencies in
`requirements.txt`, a modern JavaScript-enabled browser, and a checkout with
the tracked reference Parquet files. Run the following in PowerShell from the
repository root. Use a private, writable local folder; it must not contain
another user's or production data.

```powershell
python -m pip install -r Frontend\BlazorTenderTool\pyside6\requirements.txt
dotnet restore Frontend\BlazorTenderTool\blazor\TenderTool.sln
dotnet build Frontend\BlazorTenderTool\blazor\TenderTool.sln -c Release

$work = Join-Path $env:LOCALAPPDATA 'TenderTool\developer-setup'
New-Item -ItemType Directory -Force -Path $work | Out-Null
python Frontend\BlazorTenderTool\pyside6\tools\export_scheme_reference_data.py --output-dir $work
$reference = Join-Path $work 'reference-data.db'
dotnet run --project Frontend\BlazorTenderTool\blazor\TenderTool.ReferenceBootstrap\TenderTool.ReferenceBootstrap.csproj -c Release --no-build -- `
    (Join-Path $work 'scheme_reference_data.json') `
    (Join-Path $work 'scheme_reference_data.sha256') `
    $reference 'Initial local development snapshot'
```

Check each command's exit code. The bootstrap requires a **new, nonexistent**
database path and refuses to overwrite an existing file, even for an identical
snapshot. It verifies the SHA-256 sidecar and validates the snapshot before
creating the file, applies the EF migrations, and transactionally publishes
version 1 with the OS user identity, supplied reason and source checksum.
The directory must already exist and be writable. An error after creation can
leave a partial database: inspect it and choose a new path or remove only that
known incomplete file after confirming it contains no needed data. Do not
delete or overwrite a live database.

```powershell
$env:TENDERTOOL_REFERENCE_DB = $reference
$env:LocalAutosave__ListenUrl = 'http://127.0.0.1:5160'
$env:ASPNETCORE_ENVIRONMENT = 'Production'
```

Start FastAPI first in a separate PowerShell window from `BackendEngine`, with
the same reference database path:

```powershell
$reference = Join-Path $env:LOCALAPPDATA 'TenderTool\developer-setup\reference-data.db'
$env:TENDERTOOL_REFERENCE_DB = $reference
Set-Location BackendEngine
python -m uvicorn pricing_api:create_app --factory --host 127.0.0.1 --port 8000
```

Then run Blazor in the first PowerShell window. Blazor reads and imports Scheme
reference data through the loopback FastAPI API; FastAPI and Blazor must point to
the same `TENDERTOOL_REFERENCE_DB` file.

```powershell
dotnet run --project Frontend\BlazorTenderTool\blazor\TenderTool.Web\TenderTool.Web.csproj -c Release --no-build --no-launch-profile
```

Open the configured loopback URL. Scheme should show the published reference
data version. Stop each process with Ctrl+C. `Development` is available for
local debugging and uses `appsettings.Development.json` and launch profiles;
Release is a build configuration, not an ASP.NET environment. Use the
`Production` environment and `--no-launch-profile` for the Release command above.

```powershell
dotnet test Frontend\BlazorTenderTool\blazor\TenderTool.sln -c Release
Set-Location Frontend\BlazorTenderTool
python -m tests.run_tests
Set-Location ..\..
python .migration\tools\code_standards.py --baseline --changed-since d560fa1
dotnet test Frontend\BlazorTenderTool\blazor\TenderTool.Tests\TenderTool.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~SemanticClosureTests|FullyQualifiedName~ProductMatrix|FullyQualifiedName~Ctr|FullyQualifiedName~Validation|FullyQualifiedName~Compatib'
```

The full .NET suite includes the Python-to-EF reference equivalence test and
therefore needs Python and its dependencies. The source checkout is the tested
run layout; a standalone published deployment has not been validated.

## Reference data

`export_scheme_reference_data.py` reads the existing Python/Parquet master
data, cross-checks the legacy lookups, and emits deterministic schema-version-1
JSON, a SHA-256 sidecar and a legacy lookup oracle. The standalone bootstrap
validates normalization, relationships and schema, applies the EF migrations,
and transactionally publishes the initial snapshot and audit provenance.
During normal operation, FastAPI owns Scheme reference-data reads and the
loopback-only, checksum/idempotency-guarded import endpoint. Blazor does not
open this SQLite database directly. The API does not automatically migrate or
initialize the database on startup.

`TENDERTOOL_REFERENCE_DB` selects the SQLite file. Without it, the default is
`%LOCALAPPDATA%\TenderTool\reference-data.db`; do not assume that a pre-existing
developer database exists. Set the variable in both the FastAPI and Blazor
process environments so they share the same file. FastAPI does not create an
empty file or schema; it reports unavailable reference data if the database,
settings or published version is absent. An older incompatible schema can
fail queries; there is no automatic source-freshness or migration-version
check. Verify the version shown in Scheme and run
`SchemeReferenceImportEquivalenceTests` to compare supported lookups against
the legacy data.

For a new snapshot, run the exporter and bootstrap into a **new** database,
verify parity, then stop both processes and switch the configured path after
the snapshot has been approved. Preserve the old database and its SQLite WAL
state using an appropriate SQLite-consistent backup. The importer accepts a
repeated identical checksum, but rejects a different source after publication;
the bootstrap command deliberately only creates new databases. No Scheme
administration UI is provided.

Product and ORB references are separate tracked Parquet files configured by
`ProductReferenceFiles` and `OrbReferenceFile` in `appsettings.json`; their
default relative paths are resolved against the Web content root. Deploy these
files with the expected layout or configure every path explicitly. The
checked-in default path separators are Windows-specific; Linux hosting needs
platform-appropriate overrides and independent validation.

## Autosave and persistence

FastAPI owns autosave persistence in
`%LOCALAPPDATA%\TenderTool\api-autosaves.sqlite3`; set
`GAP_AUTOSAVE_DATABASE_PATH` to override it. The API also accepts
`GAP_AUTOSAVE_RETENTION_DAYS` (default 30),
`GAP_AUTOSAVE_LEASE_SECONDS` (default 120), and
`GAP_AUTOSAVE_MAX_SNAPSHOT_BYTES` (default 64 MiB). Run FastAPI on loopback
before Blazor; autosave requests are accepted only from loopback clients, and
Blazor rejects a non-loopback `PricingApi:BaseUrl`.

On startup, Blazor checks the configured legacy `LocalAutosave:DatabasePath`
(or the old `%LOCALAPPDATA%\TenderTool\autosave.db` default) read-only. If it
exists, rows are fingerprinted and imported idempotently; FastAPI records
completion only after the source remains unchanged. The original database is
never modified or deleted. Stop any older Blazor instance before migration.
An import conflict, unavailable API, or changed source prevents Blazor startup
and requires resolving the reported issue before retrying. The periodic save
interval remains 30 seconds; editor operations also save. Expired, unleased
snapshots are pruned on save/list. Retention and leases are operational
recovery, not a backup policy.

Quotes > Local recovery lists unleased snapshots. **Recover copy** persists the
candidate before replacing the current tender and retains the original
snapshot; **Clear autosave** removes the chosen recoverable entry. A connected
session's snapshot is leased; a disconnected session releases its lease or it
expires. Failures are shown and logged; preserve the last committed database
and export progress before troubleshooting. Corruption is not automatically
repaired. Secure the database, sidecars, backups and downloads as member data.

Progress `.ttsave` files and autosave blobs use a versioned ZIP container with
JSON state/lineage and Parquet member sheets; supported native and legacy
Python JSON can also be opened. Open replaces the whole tender only after
validation and a successful local persistence handoff. The accepted persistence
contract and explicit transfer dispositions are in
[the generated audit](Tender_Tool_Persistence_Completeness_Audit.md); the
[product matrix](Tender_Tool_Product_Persistence_Matrix.md) and its JSON
evidence cover 516 keys. New state must be added to that contract rather than
silently omitted.

## Validation authority and decisions

Use the PySide6 behaviour unless an owner decision supersedes it. The later
FINAL-4 section of [the validation audit](Tender_Tool_Product_Validation_Audit.md)
supersedes earlier open questions: active FLEX category multiples reject
negative values but allow zero; inactive ORB age bands remain stored and do not
block validation until re-enabled. Custom NRA is required for members in
allocated relevant categories; spouse products use the member's GLA-sheet NRA.
Retained hidden values, including invalid drafts, must survive persistence.
Do not infer a general signed-number prohibition.

## CTR and important tests

Web CTR generation builds OpenXML/ZIP in memory from the mapped schema; it does
not require Excel automation or a runtime workbook template. Product dependency
and lineage checks gate export, but do not assume this is a comprehensive
final-quote validation gate. Browser download names are sanitized, and the
browser chooses the destination; the app can confirm handoff, not disk storage.
Direct non-Web path APIs can write to a caller-supplied path. Existing CTR
tests compare representative layouts and data against reference fixtures and
Tech Tool expectations; ORB details have no mapped CTR cells.

- Product coverage: `ProductMatrixRoundTripTests`, `ProductMatrixRetentionTests`.
- Closure and lineage: `SemanticClosureTests`, `LineageContractEvidenceTests`,
  `LineageApplicationProducerTests`, `LineageMetadataPersistenceTests`.
- Compatibility and recovery: `StatePersistenceTests`,
  `QuoteStatePersistenceTests`, `AutosaveRecoveryTests`, `ProgressFileServiceTests`.
- CTR: `CtrExportTests`, `CtrDownloadTests`, `CtrCatinputWriterTests`.
- Validation: `ValidationTests`, `AgeBandValidationTests`,
  `MemberCensusValidationTests`, `OrbDetailEditorTests`.
- Reference bootstrap and parity: `ReferenceBootstrapTests`,
  `SchemeReferenceImportEquivalenceTests`.

## Intentional differences and follow-ups

- Owner decisions for active FLEX and inactive ORB are described above. CTR
  blocks invalid GLA-dependent product allocations rather than producing an
  invalid workbook; ORB details are not mapped by either implementation.
- Browser-native file pickers and downloads replace desktop file dialogs.
  The earlier [visual contract](Tender_Tool_UI_Visual_Contract.md) documents
  layout/affordance differences and incomplete pixel comparison; do not treat
  its older readiness wording as a new functional regression.
- A shared/server deployment needs a separate architecture and security
  decision: authentication, authorization, user-isolated recovery, secure
  storage, monitoring, retention and deployment topology are not provided by
  the loopback local-user design. Linux packaging/path overrides, pilot
  feedback and operational monitoring remain post-handover work.
