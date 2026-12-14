# Tender Tool

Desktop application for capturing, validating, processing and exporting Tender Tool quotation data.

The current application is a Python/PySide6 desktop application. The repository also contains the business-rule master data, generated runtime reference data, automated tests and existing Windows deployment tooling.

## Status

This repository was established from the working Tender Tool desktop application as a clean Git baseline.

Baseline validation:

- Full automated test suite passing
- 193 Python tests passing
- Local-development paths made portable
- Runtime/archive data excluded from Git
- Source-level secret scan completed
- Business reference assets reviewed separately

## Project structure

The Python application root is `pyside6/`:

- `pyside6/benefits/` - benefit-specific logic
- `pyside6/calculators/` - calculation modules
- `pyside6/core/` - core models, settings and application state
- `pyside6/dataio/` - import, export, autosave and persistence
- `pyside6/products/` - product-specific business logic
- `pyside6/rules/` - validation and master-data rules
- `pyside6/ui/` - PySide6 user interface
- `pyside6/tests/` - automated and golden-file tests
- `pyside6/tools/` - build, conversion and maintenance tools
- `shared/` - shared runtime Parquets, source workbooks and test fixtures
- `docs/historical/` - historical desktop and workbook-layout notes
- `docs/audits/historical/` - historical audit snapshots
- `pyside6/main.py` - desktop application entry point
- `pyside6/run.bat` - Windows launcher
- `pyside6/sync_and_run.py` - deployment/cache synchronization launcher
- `pyside6/ship_rules.py` - deployment package allowlist
- `pyside6/requirements.txt` - Python dependencies
- `pyside6/manifest.json` - desktop cache-package manifest

## Local development

The development checkout can live anywhere on the local machine.

Current development location:

`C:/Dev/tender_tool`

The application no longer requires the historical J: project path when run directly.

### Python

The existing application is currently validated using Python 3.10.

Install dependencies from the Python application root:

`cd C:/Dev/tender_tool/pyside6`

`python -m pip install -r requirements.txt`

## Running the application locally

From the Python application root:

`cd C:/Dev/tender_tool/pyside6`

`python main.py`

From the repository root, `python pyside6/main.py` is also supported. The application uses
the repository root as its default source root when launched directly. The canonical Windows
launcher is `pyside6/run.bat`; root `run.bat` is a transitional delegate.

Runtime data such as autosave files and logs is stored outside the source tree under the user's local Tender Tool application directory.

## Documentation and evidence

- [Historical desktop run notes](docs/historical/HOW_TO_RUN.md) and
  [workbook-layout notes](docs/historical/CTT_layouts.md) preserve earlier context.
- The [parity register](docs/audits/historical/Tender_Tool_Migration_Parity_Register.md)
  records its original baseline, not current project status.
- The root [validation audit](Tender_Tool_Product_Validation_Audit.md) and
  [visual contract](Tender_Tool_UI_Visual_Contract.md) retain historical findings and
  remain there because the protected handover links to them.
- Generated [persistence audit](Tender_Tool_Persistence_Completeness_Audit.md),
  [product matrix](Tender_Tool_Product_Persistence_Matrix.md),
  [matrix data](Tender_Tool_Product_Persistence_Matrix.json), and
  [StateGraph manifest](Tender_Tool_Reachable_State_Manifest.md) remain at root:
  generators, tests and protected documentation use those canonical paths.
- `Archive/`, `backup/`, `Autosave Audit/`, and local evidence are not documentation
  sources; retain or remove individual items only after owner review.

## Configuration

### Blazor local application

The functional Blazor migration is complete at handover baseline `d560fa1`.
The [developer handover](TENDER_TOOL_BLAZOR_HANDOVER.md) and
[release-readiness report](TENDER_TOOL_RELEASE_READINESS.md) record that baseline;
their Python paths and test counts predate the `pyside6/` move. For a new local
reference database, from the repository root run:

```powershell
python -m pip install -r Frontend\BlazorTenderTool\pyside6\requirements.txt
$work = Join-Path $env:LOCALAPPDATA 'TenderTool\developer-setup'
New-Item -ItemType Directory -Force -Path $work | Out-Null
python Frontend\BlazorTenderTool\pyside6\tools\export_scheme_reference_data.py --output-dir $work
$reference = Join-Path $work 'reference-data.db'
dotnet run --project Frontend\BlazorTenderTool\blazor\TenderTool.ReferenceBootstrap\TenderTool.ReferenceBootstrap.csproj -- `
    (Join-Path $work 'scheme_reference_data.json') `
    (Join-Path $work 'scheme_reference_data.sha256') `
    $reference 'Initial local development snapshot'
$env:TENDERTOOL_REFERENCE_DB = $reference
```

Check each command for errors. The bootstrap requires a new, nonexistent database
path and does not overwrite existing data. The handover describes configuration,
verification and deployment limitations. Start FastAPI first in a separate
PowerShell window, setting the same reference database path:

```powershell
Set-Location .\BackendEngine
$env:TENDERTOOL_REFERENCE_DB = $reference
python -m uvicorn pricing_api:create_app --factory --host 127.0.0.1 --port 8000
```

In the Blazor PowerShell window, set the path there too and start the trusted-local-user
application with .NET 8:

```powershell
Set-Location BackendEngine
$reference = Join-Path $env:LOCALAPPDATA 'TenderTool\developer-setup\reference-data.db'
$env:TENDERTOOL_REFERENCE_DB = $reference
python -m uvicorn pricing_api:create_app --factory --host 127.0.0.1 --port 8000
```

In a second PowerShell window opened at the repository root, set the same path
and start Blazor:

```powershell
$reference = Join-Path $env:LOCALAPPDATA 'TenderTool\developer-setup\reference-data.db'
$env:TENDERTOOL_REFERENCE_DB = $reference
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --no-launch-profile --project Frontend\BlazorTenderTool\blazor\TenderTool.Web\TenderTool.Web.csproj
```

Development enables the scoped static-asset mappings for this source-checkout
command. Blazor routes Scheme reference reads and imports through FastAPI; both
processes must use the same SQLite file. The application is not a shared-server deployment.

Open <http://127.0.0.1:5160/>. The application is restricted to a trusted local
user. Scheme editing requires a migrated reference database and a published,
validated snapshot; absent reference data is reported rather than replaced
with sample options.

#### Pricing Build demo delivery status

The meeting audit counts 9 of 15 active requirements complete in practical
terms; the strict technical count is 8 of 15 because replacement-level member
lineage is incomplete. Claims Experience is deferred pending business policy,
and GhostDraft is deferred and outside the active count.

Six active requirements remain blocked: Family Cover standard/custom scales
need an approved scale table; age-related caps need an approved product-cap
matrix and downstream evidence; TIP needs GAP Pricing Engine and CTR-loader
evidence; SCIC needs an approved calculator and mortality basis; member JSON
automation needs an approved census contract; and member validation needs
approved product-to-sheet/allocation rules.

The checker package does not include final pricing results and is not final
pricing approval. Its member replacement-history limitations are noted below.

#### Claims experience

**Deferred / policy blocked** for the meeting audit: product applicability,
period duration, recency date, previous-insurer sufficiency, usable-period
metrics and the pricing-readiness boundary require approval. GhostDraft is
also deferred. Neither is included in the 15 active meeting requirements.

The Quotes page accepts manually entered, product-specific claims periods.
An attachment identifier is only a reference: the application does not parse
or verify a claims file, and a file's presence is not evidence of valid
experience. Periods are inclusive date ranges and need an insurer and an
entered incurred amount, paid amount or claim count (zero is permitted).
Premium or exposure alone does not establish a usable claims period. Drafts
can be saved with findings.

The `ClaimsExperience` configuration in
[appsettings.json](dotnet/TenderTool.Web/appsettings.json) defaults to six
calendar months, five periods per product and five periods for each previous
insurer. The previous-insurer threshold is a provisional configurable
decision, not an approved actuarial rule. Configure `ProductApplicability`
using canonical product codes and an explicit `RequiresHistory` value; each
entry can independently set `CheckRecency`, `CheckMinimumPeriods`,
`CheckContinuity`, `CheckInsurers`, and `CheckPreviousInsurer`. No product
applicability is assumed by default.

Set `RecencyBasis` to `ExperienceProducedOn`, `LatestPeriodEnd`, or `Both`
after business approval. A period cannot end after the review date or, when
supplied, the experience production date. The recency boundary is strict: exactly six calendar
months is outside the window. Until both the product applicability and
recency basis are configured, relevant claims requirements fail closed and
the quote is shown as not claims-ready. Experience and insurer changes are
user-supplied; they must still be checked against the source documents.

Claims findings are shown on the Quotes page and recomputed after recovery.
They do not constitute an overall pricing-readiness decision, and CTR
downloads are not blocked or populated with claims data by this feature.
Existing progress files without claims data remain loadable.

#### Checker package

On the Quotes page, **Download checker package** produces a ZIP containing
the current quote's existing CTR and a separate `Checker Review.xlsx`.
The review workbook lists selected product/category allocations, member-sheet
counts, recorded lineage events and available validation findings. Its Product
Configuration Review compares saved values with CTR cells and marks inactive,
suppressed and known template-fallback values. Value origin and some detail
applicability are unknown when the application does not record enough evidence.
It is not pricing approval and contains no final pricing results. Member
validation is not run when the calculation date is missing; the workbook says so.

The change report uses CTR row references when available and redacts ID-number
changes. Removed rows may only have an event reference. Lineage covers recorded
events, not necessarily every historic assumption or transformation. The
accompanying CTR contains sensitive member data, including identifiers; restrict
access. It may also contain template defaults or retained inactive details, so
check selection flags before interpreting those values. The CTR ORB block
currently writes template defaults rather than the stored ORB detail. Member
calculated preview values are not persisted as member data or captured in
lineage; replacement events record counts rather than a reconstruction of
individual omitted members. Tender JSON import replaces the tender and its
quote lineage; it does not record an event in the new quote for discarded
member data from the previous tender.

The enterprise presentation uses the desktop palette in
[pyside6/ui/style.py](pyside6/ui/style.py):
green accents, a navy workspace header and white surfaces. Shared web design
tokens and form styles live in [app.css](dotnet/TenderTool.Web/wwwroot/app.css),
with layout-specific styling beside the Razor components. Primary actions use
the darker palette green for readable white labels. Application stylesheet URLs
include content versions so a normal page reload picks up visual updates.

Visual references are [Tabler](https://github.com/tabler/tabler) for dashboard
layout and form density, [Fluent UI Blazor](https://github.com/microsoft/fluentui-blazor)
for enterprise interaction patterns, and [MudBlazor](https://github.com/MudBlazor/MudBlazor)
for form consistency. These are inspiration, not installed dependencies.
The implementation retains the existing Blazor/Bootstrap stack and system fonts;
it does not fetch remote UI assets or reproduce an official Old Mutual logo.

#### Browser progress files

Open **Progress files** to download the current tender as a `.ttsave`, including
supported quotes, incomplete Scheme details, selections, categories, members and
lineage. The browser chooses the download location; a successful handoff does
not confirm that the file reached disk. Treat downloaded files as sensitive.

To open progress, download a backup first, choose one `.ttsave` or supported
native/Python legacy progress JSON, acknowledge replacement, then select
**Open and replace current tender**. Selecting a file alone changes nothing.
Opening replaces the whole tender, not just its selected quote. Parsing and
local persistence must succeed before the current tender is replaced; failures
leave it unchanged and display an error that can be retried. Tender extraction
JSON and CTR exports are not progress files.

The `ProgressFiles` section in
[appsettings.json](dotnet/TenderTool.Web/appsettings.json) controls the limits:

| Limit | Default |
|---|---:|
| Uploaded file | 64 MiB (67,108,864 bytes) |
| Total expanded archive | 256 MiB (268,435,456 bytes) |
| Aggregate Parquet rows | 1,000,000 |

Transfers use browser streams without application base64 encoding or server
temporary user files. Browser acceptance verified actual downloaded-Blob
reopening, native/Python compatibility, rejection and retry, local recovery,
and layouts at 375, 768 and 1440 pixels. Physical disk storage remains outside
the application's confirmation boundary.

### Python configuration

Runtime configuration is handled by `pyside6/core/settings.py`.

Supported environment variables:

- `TENDERTOOL_HOME`
- `TENDERTOOL_SOURCE_ROOT`
- `TENDERTOOL_LAN_AUDIT_DIR`
- `TENDERTOOL_LOG_LEVEL`

### TENDERTOOL_HOME

Controls the per-user Tender Tool application directory.

By default this resolves under `%LOCALAPPDATA%/TenderTool`.

### TENDERTOOL_SOURCE_ROOT

Overrides the application source/deployment root.

For direct development, the default is the current project checkout.

The existing shared deployment launcher explicitly sets this variable before launching the locally cached application.

### TENDERTOOL_LAN_AUDIT_DIR

Controls the optional LAN autosave-audit location.

The LAN audit copy can be disabled with `TENDERTOOL_LAN_AUDIT_DIR=off`.

### TENDERTOOL_LOG_LEVEL

Supported levels are `DEBUG`, `INFO`, `WARNING`, and `ERROR`.

## Automated tests

Run the complete test suite from `pyside6/` with:

`python -m tests.run_tests`

Current Python baseline:

- 193 passed
- 0 skipped
- 0 failed

Changes should not be committed unless the relevant tests pass.

## Master data

The application uses human-editable Excel master files together with generated Parquet runtime files.

### Scheme/master validation data

Source: `shared/master-data/scheme/tender_tool_master_validations.xlsx`

Generated runtime files:

- `shared/master-data/scheme/master_validation_list.parquet`
- `cross_field_rules.parquet` (PySide6-only)
- `shared/master-data/scheme/doer_checker.parquet`
- `shared/master-data/scheme/industry_map.parquet`

From `pyside6/`, regenerate with `python -m tools.master_to_parquet`.

The converter resolves shared sources from the repository root and no longer depends on a
specific drive letter.

### Category master data

Source: `shared/master-data/category/tender_tool_category_master.xlsx`

Generated runtime files include:

- `category_fields.parquet`
- `category_detail_fields.parquet`
- `category_dropdowns.parquet`
- `category_keyed_caps.parquet`
- `category_cross_field_rules.parquet`
- `category_open_items.parquet`

Regenerate runtime files after editing the workbook from `pyside6/` with
`python -m tools.category_to_parquet`. `tools.build_category_master` is the historical
workbook constructor, not the editor:
rerunning it replaces later workbook changes.

Member gender, status and judgement codes and the GIP/TIP detail groups have
existing calculation and saved-value semantics. Their immutable compatibility
bootstrap is checked against the workbook-generated choices in both runtimes;
unsupported additions, removals and malformed ordering fail explicitly when the
group is read. Changing those codes requires a separate compatibility migration.
Dropdown ordering remains editable. A blank member judgement is a clear action,
not a stored dropdown value; unknown pasted judgement text retains Python's
existing reset-on-validation behavior.

The local Blazor product registry reads the five category Parquet files plus
`shared/master-data/category/field_defaults.parquet` asynchronously at startup. Paths are configured in
`ProductReferenceFiles` in `dotnet/TenderTool.Web/appsettings.json`, relative to the
Web content root. Missing files, missing columns, duplicate identities or invalid
required defaults fail explicitly; no sample products or operational fallbacks
are supplied. Restart the app after editing and regenerating these files.

The approved Python-default reconciliation is reproducible and dry-run by default:

```powershell
Push-Location pyside6
python -m tools.migrate_product_defaults
python -m tools.migrate_product_defaults --apply --backup-dir <new-backup-directory>
Pop-Location
```

It fills missing defaults from the existing Python products, restores their
declared shared/variant field scopes, and clones existing field metadata for
missing variant defaults. It never overwrites populated defaults or invents
unmapped fields. The workbook remains the editable source; the existing converter
regenerates only `category_fields.parquet`. Application requires a new backup
directory, which receives both original files and a source-hashed audit.
If validation fails, no runtime files are replaced. For rollback, stop the app
and restore both original files from that backup, not only the Parquet file.

Verification: all-product/all-variant Python blank-category defaults remained
unchanged; the real .NET product registry initializes from these files and
the Python V3 progress golden loads, saves and reloads with its Initial hash intact.

### ORB master data

Source: `shared/master-data/orb/orb_master.xlsx`

Generated runtime file: `shared/master-data/orb/orb_master_data.parquet`

From `pyside6/`, regenerate with `python -m tools.orb_to_parquet`.

## Windows desktop package

The desktop deployment uses an explicit runtime package boundary.

`pyside6/run.bat` launches the cache synchronizer. Its manifest-listed package contains
the application runtime under `pyside6/` and required Parquets under `shared/`; tests,
maintenance tools, source workbooks, documentation, .NET files and governance files are
excluded. The cache is verified before launching `pyside6/main.py`. Root `run.bat` is a
transitional delegate for documented existing shortcuts.

The launcher sets `TENDERTOOL_SOURCE_ROOT` explicitly, allowing the deployed model to coexist with direct local development.

## Git workflow

The default branch is `main`.

Before making changes:

`git status`

Review modifications with:

`git diff`

Run tests:

From `pyside6/`, run `python -m tests.run_tests`.

Then stage and commit a logical unit of work:

`git add .`

`git commit -m "Describe the change"`

For larger work, create a feature branch:

`git switch -c feature/example`

## Files intentionally excluded from Git

The `.gitignore` excludes runtime and historical material including:

- `Archive/`
- `backup/`
- `Autosave Audit/`
- `autosave/`
- `logs/`
- `rescued/`
- `__pycache__/`
- `.venv/`

Generated application bundles and local secret/configuration files are also excluded.

Git should now be used for source history rather than creating `_dev`, `_BACKUP`, or `.bak` copies inside the working tree.

## Security and data handling

Do not commit:

- passwords
- access tokens
- API keys
- credentials
- `.env` files
- customer/member census data
- tender working files
- autosave files
- logs

The repository contains business reference/master data required by the desktop application.

Some reference data includes internal staff names used by the Doer/Checker functionality. The repository should therefore remain within an organisation-approved source-control environment unless that reference data is redesigned or removed.

## Repository baseline

Initial local Git baseline:

`b7ffa54` - Baseline Tender Tool desktop application

The baseline was established after the full automated test suite passed.

## Future architecture

The existing desktop application should remain functional while the Tender Tool evolves.

The likely long-term direction is:

1. User interface
2. Application/API services
3. Tender business rules
4. Persistence and integrations

Core business rules, calculations, validation logic and tests should be preserved rather than rewritten unnecessarily.

This allows the working Tender Tool to serve as the verified functional baseline for a future hosted implementation.
