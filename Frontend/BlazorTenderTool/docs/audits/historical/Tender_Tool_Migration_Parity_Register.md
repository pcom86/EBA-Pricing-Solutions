# Tender Tool Python-to-Blazor Parity Register

> Historical evidence snapshot; paths, test counts and conclusions reflect its recorded baseline.

Updated: 2026-11-26

This is the initial evidence register for the migration. It is deliberately
conservative: controller task completion, project builds and test-suite passes
do not establish UI or behavioral parity by themselves. `Partial` means the
capability exists or has some executable evidence, but the complete Python
contract has not been traced against the target. No broad capability below is
marked `Verified`.

## Current evidence baseline

- Branch: `feature/migration-orchestrator`; HEAD: `fdb8567`.
- `python .migration\tools\tt.py status`: 149 completed tasks, none in progress
  or parked, and no next eligible task. The completed manifests cover 49 P1
  domain tasks, 40 P1.5 structure tasks, 16 P2 application tasks and 44 P3
  Blazor tasks.
- The modified `.migration/current-task.yaml` still identifies `TT-DISC-002`
  as backlog/read-only discovery with a `TT-DISC-001` dependency. It is not
  aligned with the controller's completed phase state.
- `Tender_Tool_Blazor_Migration_Plan.md` was not present in the repository.
  The earlier `.migration/reports/TT-DISC-001-coverage.json` is an inventory
  generated on 2026-11-05, not current parity proof.
- `dotnet build dotnet\TenderTool.sln`: passed, 0 warnings and 0 errors.
- `dotnet test dotnet\TenderTool.sln --no-build`: passed, 1,041 tests.
- `python -m tests.run_tests`: passed, 187 tests. The 108-test figure in the
  repository instructions is a stale baseline.
- Two existing isolated-browser evidence records cover Scheme and Progress
  flows: `.migration/evidence/P3.scheme.page.browser.json` and
  `.migration/evidence/P3.progress.page.browser.json`. They report functional
  and responsive checks, but are not image-based visual regression tests.
- The .NET test project is xUnit with SQLite integration tests. No bUnit or
  Playwright test package or image-comparison suite was found.

## Capability register

Status order in the parity column is **UI / functional / validation /
persistence**. `N/A` is used where the capability has no UI responsibility.
The C# test paths identify candidate executable evidence; exact assertion-by-
assertion cross-runtime comparison remains part of the missing work unless the
evidence column explicitly says otherwise.

| Feature ID | Python workflow, sources and tests | Blazor route/component; C# implementation and tests | UI / functional / validation / persistence | Master-data source | Evidence, missing work, migration task and disposition |
|---|---|---|---|---|---|
| `domain.quote.lifecycle` | `core/app_state.py`, `core/quote.py`; `tests/test_domain_lifecycle.py`, `tests/test_golden.py` | `/quotes`; `Domain/Quotes/TenderState.cs`, `Quote.cs`, `Application/Quotes/QuoteService.cs`; `Tests/Quotes/QuoteLifecycleTests.cs`, `QuoteServiceTests.cs` | N/A / Partial / Partial / Partial | In-memory quote state; product registry | Python tests cover selection, deletion, limits and copy scope. Cross-runtime assertion mapping remains. Tasks: `P1.core.quote`, `P1.core.app_state`, P3 Quotes and final parity. Disposition: Partial. |
| `domain.category.lifecycle` | `core/categories.py`, `core/constants.py`; `tests/test_domain_lifecycle.py` | `/setup`; `Domain/Categories/Category.cs`, `CategoryId.cs`, `CategorySet.cs`; `Tests/Quotes/CategoryLifecycleTests.cs` | Partial / Partial / Partial / Partial | Stable category-code invariant; category names are tender state | Python tests cover count, naming, ordering, code reuse and cleanup. Compare every boundary and cleanup assertion. Tasks: `P1.core.categories`, `P3.setup.categories`. Disposition: Partial. |
| `domain.scheme.validation` | `core/models.py`, `rules/validation.py`; `tests/test_golden.py`, `tests/test_selection_variants.py`, `tests/test_age_band_integration.py` | `/scheme`; `Domain/Schemes/*`, `SchemeValidator.cs`; `Tests/Schemes/SchemeTests.cs`, `SchemeValidatorTests.cs` | Partial / Partial / Partial / Partial | Scheme option/reference data | Scheme page and isolated-browser evidence exist; the complete requiredness, message, trigger and quote-type matrix is not mapped. Tasks: `P1.core.models`, `P1.rules.validation`, `P3.scheme.editor`, `P3.scheme.page`. Disposition: Partial. |
| `domain.input.coercion` | `core/coerce.py`; downstream coverage in rules, products and UI | C# coercion call sites require a current symbol-level crosswalk; the 2026-11-05 inventory did not identify one | N/A / Partial / Partial / N/A | None; conversion behavior is a stable contract | Compare blank/null/zero, boolean, numeric and date inputs against Python callers. Task: `P1.core.coerce`; follow-up task ID not reconciled. Disposition: Partial. |
| `infrastructure.scheme.reference-data` | `rules/scheme_master_data.py`; `tests/test_scheme_reference_export.py`, `tests/test_infrastructure.py` | `/scheme`; `Application/Schemes/*`, `Infrastructure/Schemes/EfSchemeReferenceData.cs`, import reader; `Tests/Schemes/EfSchemeReferenceDataTests.cs`, `SchemeReferenceImportEquivalenceTests.cs`, snapshot tests | Partial / Partial / Partial / Partial | Legacy validated Scheme Parquet export, imported into versioned EF SQLite reference data | Python tests cover ordering, checksum, numeric representation, commission lookup and wildcard behavior. Target contracts and browser flow exist; recheck current DB publication/reconciliation and all lookup cases. Tasks: Scheme reference-data P1/P2 tasks and `P3.scheme.editor/page`. Disposition: Partial. |
| `infrastructure.scheme.reference-administration` | No Python administration UI identified; source data is maintained through validated reference files | No Blazor admin route identified; EF audited entities, commands and migrations exist; `Tests/Schemes/ReferenceDataDbContextTests.cs`, importer tests | Not started / Partial / Partial / Partial | Versioned Scheme reference-data database and import provenance | Persistence/audit model is present; authorized write UI, actor authorization and end-to-end administration workflow are not established. Task ID: not provisioned. Disposition: Not started. |
| `domain.product.catalog-selection` | `products/__init__.py`, `products/base.py`, `core/selection.py`; `tests/test_selection_variants.py`, `tests/test_persistence.py` | `/setup` and benefit routes; `Domain/Products/ProductRegistry.cs`, `Product.cs`, `Core/Selection.cs`; registry and selection tests | Partial / Partial / Partial / Partial | Product reference files plus the current canonical registry/aliases | Existing registry has a literal canonical code order and alias map; it is guarded by contract tests but should be reviewed against the no-hardcoded-product policy. Tasks: P1 product/selection tasks, `P3.setup.variants`, `P3.master_data.choice_parity`. Disposition: Partial. |
| `domain.product.category-rules` | `products/*.py`, `products/rules.py`; `tests/test_selection_variants.py`, `tests/test_golden.py`, `tests/test_ctr_branches.py` | Product editors under `/benefits/*`; `Domain/Products/*`, category/benefit state; targeted `Tests/Products/*`, `Tests/Benefits/*` | Partial / Partial / Partial / Partial | Parquet product fields, defaults, dropdowns, keyed caps and cross-field rules | Fifteen product models and many editors exist. Build green is not a per-product field/default/hidden/locked/export parity proof. Tasks: P1 product tasks and the corresponding `P3.benefits.*` tasks. Disposition: Partial. |
| `domain.product.availability` | `rules/product_availability.py`; `tests/test_selection_variants.py` | `/setup`; `Domain/Rules/ProductAvailability.cs`; product availability tests | Partial / Partial / Partial / Partial | Product dependency rules from the product reference contract | Compare GLA dependencies, variant compatibility, locked allocations and stale values. Tasks: `P1.rules.product_availability`, `P3.setup.allocations`, `P3.setup.variants`. Disposition: Partial. |
| `infrastructure.category.reference-data` | `rules/category_master_data.py`, `rules/field_defaults.py`; category/master-data and selection tests | Setup and benefit routes; `Infrastructure/Products/LocalProductReferenceLoader.cs`, `LocalProductReferences.cs`; `Tests/Products/LocalProductReferenceTests.cs` and product contract tests | Partial / Partial / Partial / Partial | `category_fields.parquet`, `category_detail_fields.parquet`, `category_dropdowns.parquet`, `category_keyed_caps.parquet`, `category_cross_field_rules.parquet`, defaults Parquet | Runtime sources are configured Parquet files. Reconcile all imported rows and validate each field/choice/default and dependency; do not replace the pipeline without reconciliation. Tasks: `P1.rules.category_master_data`, `P1.rules.field_defaults`, `P3.master_data.choice_parity`. Disposition: Partial. |
| `domain.benefit.details` | `benefits/benefit_details.py`, `benefits/premium_refund.py`; age integration and golden tests | `/setup` and `/benefits/*`; `Domain/Benefits/*`, product detail editors; related benefit tests | Partial / Partial / Partial / Partial | Benefit fields and defaults from product reference data | Editors exist, including rich-detail workflows. Compare visibility, defaults, null/blank handling, copy semantics and export fields per benefit. Tasks: P1 benefit tasks and `P3.benefits.*`. Disposition: Partial. |
| `domain.age-band.validation` | `rules/age_band_validation.py`, `rules/age_band_integration.py`; `tests/test_age_band_validation.py`, `test_age_band_rules.py`, `test_age_band_integration.py` | Benefit/member age workflows; `Domain/Rules/AgeBandValidation.cs`; focused age-band tests | Partial / Partial / Partial / Partial | Benefit-specific age-band source data | Python tests identify inclusive boundaries, shared-boundary overlap, gaps, blank rows and threshold order. Compare all boundary cases and callers. Tasks: `P1.rules.age_band_validation`, `P1.rules.age_band_integration`, related `P3.benefits.extended_family.detail`. Disposition: Partial. |
| `domain.age-benefit.calculation` | `calculators/age_benefit.py`; `tests/test_age_benefit.py`, `test_age_band_validation.py`, `test_age_band_rules.py` | `/members`; `Domain/Calculators/*`, `Application/Members/*`; `Tests/Members/*` | Partial / Partial / Partial / Partial | Age bands and benefit definitions | Python covers birthdays, leap day, formula rejection, caps and calculations. Compare same fixtures and all boundaries. Tasks: `P1.calculators.age_benefit`, `P3.members.age_benefit`. Disposition: Partial. |
| `domain.member.census` | `rules/member_data.py`; `tests/test_census_rules.py`, `tests/test_golden.py` | `/members`; `Domain/Rules/MemberData.cs`, `MemberCensus.cs`; `Tests/Members/*` | Partial / Partial / Partial / Partial | Member dropdown/reference choices from category master data | Member validation and editing exist. Trace each field, duplicate rule, branch, derived value and issue wording against the Python oracle. Tasks: `P1.rules.member_data.*`, `P3.members.*`, `P3.master_data.choice_parity`. Disposition: Partial. |
| `domain.member.lineage` | `core/member_lineage.py`, `core/member_lineage_replay.py`; `tests/test_member_lineage.py`, `test_shared_initials.py`, `test_persistence.py` | `/members`, `/progress`; `Domain/Core/MemberLineage*.cs`, `Infrastructure/Persistence/LineageStore.cs`; `Tests/Core/MemberLineage*Tests.cs` | Partial / Partial / Partial / Partial | No mutable business master data; lineage provenance is state | Python golden/hash/event cases and C# lineage tests exist. Complete same-fixture append, replay, hash and copy/port comparisons. Tasks: P1 lineage tasks, `P2.dataio.lineage_store`, `P3.members.cleanup/import_from_quote`. Disposition: Partial. |
| `infrastructure.state.persistence` | `dataio/state_persistence.py`, `member_store.py`, `lineage_store.py`; `tests/test_persistence.py`, `test_shared_initials.py`, `test_golden.py`, `test_infrastructure.py` | `/progress`; `Infrastructure/Persistence/StatePersistence.cs`, progress codec; `Tests/Persistence/*`, `Tests/Progress/ProgressFileCodecTests.cs` | Partial / Partial / Partial / Partial | Tender JSON/container schema and product references | Browser evidence verifies native JSON and Python legacy/container inputs for selected cases. Full format-version, malformed input, round-trip and upgrade matrix still needs a Python/C# contract register. Tasks: `P2.dataio.state_persistence.*`, `P3.progress.workflow/page`. Disposition: Partial. |
| `infrastructure.autosave.recovery` | `dataio/autosave.py`; `tests/test_infrastructure.py`, `tests/test_ui_flows.py` | `/quotes`, `/progress`, all edit routes; SQLite autosave repository/session; `Tests/Persistence/Autosave*Tests.cs` | Partial / Partial / Partial / Partial | Workspace lease/retention settings from configuration | Browser evidence covers selected recovery, restart, failed-write and retry cases against disposable SQLite. Compare remaining save/recovery/error and expiry boundaries. Tasks: `P2.local_autosave.*`, `P3.full_ui_parity`. Disposition: Partial. |
| `infrastructure.census.csv-import` | `dataio/census_csv.py`; `tests/test_infrastructure.py`, `tests/test_ui_flows.py` | `/members`; `Application/Members/MasterCensusImporter.cs`; `Tests/Members/MasterCensusImporterTests.cs` | Partial / Partial / Partial / Partial | Member column/choice reference data | Python tests cover CP1252, BOM, headers, blank lines, padding and typed errors; target has importer tests. Compare all same input fixtures and replacement confirmation. Tasks: `P2.dataio.census_csv`, `P3.members.master_census`. Disposition: Partial. |
| `application.tender.import-allocation` | `dataio/importer.py`; `tests/test_infrastructure.py`, `test_selection_variants.py`, `test_restructure.py`, `test_ui_flows.py` | `/` (Overview), Setup assignment; `Application/Import/TenderImporter.cs`, `TenderImportWorkflow.cs`; `Tests/Import/TenderImportWorkflowTests.cs` | Partial / Partial / Partial / Partial | Product registry and category mappings from validated reference data | Browser import/assignment surfaces exist. Compare malformed, unknown, null/empty, variant, multi-quote and failed-replacement cases against Python. Tasks: `P2.dataio.importer.*`, `P3.dashboard.tender_import`, `P3.setup.post_import_assignment`. Disposition: Partial. |
| `infrastructure.ctr.export` | `dataio/ctr_export.py`, `ctr_catinput_layout.py`; `tests/test_ctr_branches.py`, `test_golden.py`, `test_restructure.py` | `/progress` download panel; `Application/Import/CtrExport*.cs`; `Tests/Import/CtrExportTests.cs`, `CtrDownloadTests.cs` | Partial / Partial / Partial / Partial | Product/category layout and export reference values | Python has cell-based golden tests; target exporter tests exist. Complete workbook comparison for every branch, blank/locked field, ordering and multi-quote case. Tasks: `P2.dataio.ctr_export.*`, `P3.dashboard.ctr_download`. Disposition: Partial. |
| `infrastructure.configuration-errors` | `core/settings.py`, `core/logging_setup.py`, `ui/error_reporting.py`; `tests/test_infrastructure.py`, `tests/test_ui_flows.py` | `/Error`, application shell; `Web/Program.cs`, logging and local request policy; architecture/infrastructure tests | Partial / Partial / Partial / Partial | Environment values are configuration; UI messages are presentation text | Python has settings/error-notification tests; target has explicit visible save/import failures. Map each warning, confirmation and error wording, timing and recovery behavior. Tasks: `P1.core.settings`, `P3.progress.*`, autosave tasks. Disposition: Partial. |
| `web.quote-scheme-setup` | `ui/main_window.py`, `dashboard_page.py`, `scheme_page.py`, `setup_page.py`, `allocate_dialog.py`, `quote_port_dialog.py`; `tests/test_ui_flows.py` | `/`, `/quotes`, `/scheme`, `/setup`; corresponding Pages, `QuoteService`, `SchemeEditor`; page/workflow tests | Partial / Partial / Partial / Partial | Parquet-backed Scheme and product reference data | Isolated Scheme browser evidence exists. Confirm visual section/field order, quote-switch refresh, setup/allocations, defaults and porting end-to-end. Tasks: P3 quote/scheme/setup tasks and `P3.full_ui_parity`. Disposition: Partial. |
| `web.member-editing` | `ui/members_page.py`, `member_model.py`, `member_delegates.py`, `data_cleanup_dialog.py`, `copy_targets_dialog.py`; `tests/test_ui_flows.py` | `/members`; `Components/Members/*`, member application services; `Tests/Members/*`, `Tests/Navigation/CorePageNavigationGuardTests.cs` | Partial / Partial / Partial / Partial | Member columns, choice lists, validation parameters from master data | Editable sheets, checks, cleanup, copy and age workflows exist. Compare keyboard/paste/selection, filters, focus, exact issues, disabled states and quote isolation. Tasks: `P3.members.*`. Disposition: Partial. |
| `web.benefit-editing` | `ui/benefit_model.py`, `benefit_page.py`, `detail_page.py`, `age_benefit_dialog.py`; `tests/test_age_band_integration.py` and benefit/UI tests | `/benefits/*`; `Components/Benefits/*`, product editor pages and application editors; focused `Tests/Benefits/*` | Partial / Partial / Partial / Partial | Product field/detail/default/choice Parquet and ORB data | All planned editor routes are present. Verify each product’s conditional fields, lock/read-only states, age/detail boundary cases, exact messages and export blanks. Tasks: `P3.benefits.*`. Disposition: Partial. |
| `web.file-workflows` | `ui/file_dialogs.py`, `ui/main_window.py`; `tests/test_ui_flows.py` | `/progress`; `ProgressFileCodec`, upload/download components; `Tests/Progress/*` | Partial / Partial / Partial / Partial | Configured file size/row limits; no database-stored UI styling | Isolated browser evidence verifies selected download/open, failure, retention and size-limit cases. Desktop protected-folder behavior is intentionally replaced by browser upload/download; record as an approved difference only after decision. Tasks: `P2` persistence/import tasks, `P3.progress.workflow/page`. Disposition: Partial. |
| `web.presentation-foundation` | `ui/main_window.py`, `ui/style.py`, `ui/delegates.py`; no dedicated screenshot test | `MainLayout.razor`, `NavMenu.razor`, `wwwroot/app.css`, scoped layout CSS | Partial / Partial / Partial / N/A | CSS design tokens; UI text in components | CSS variables and responsive browser checks exist. Python shows a global quote bar and selected-product navigation; Blazor separates Quotes/Progress and lists every benefit route. No screenshot-to-screenshot comparison exists. Tasks: `P3.full_ui_parity`; proposed follow-up `P3.navigation.selected_products` is **not provisioned**. Disposition: Blocked by dirty-worktree controller guard. |
| `architecture.composition` | Python startup and module composition; architecture tests are the reference | `Program.cs`, project DI registrations; `Tests/ArchitectureTests.cs`, `DependencyInjectionTests.cs` | N/A / Partial / Partial / Partial | Environment configuration and typed reference interfaces | Build and architecture tests pass, but run-time configuration, isolation and all dependency directions need a current audit. Tasks: P1/P2/P3 composition and architecture tests. Disposition: Partial. |
| `verification.legacy-support` | `tests/run_tests.py`, `tests/_support.py`, golden files, shipping tests | `TenderTool.Tests`, Python runner and golden fixtures | N/A / Partial / Partial / N/A | Synthetic test fixtures only | Current full suites pass. No unified C#-versus-Python fixture manifest or automated visual-regression suite was found. Task: `P3.full_ui_parity` marked done by controller; follow-up verification scope remains. Disposition: Partial. |
| `discovery.package-and-template-scope` | package initializers and `products/_template_product.py`; no focused behavior tests | No runtime route; solution builds | N/A / Partial / N/A / N/A | None | Inventory status does not show whether template/documentation scope matters to the migration. Confirm not applicable or record an approved difference. Task: no current task. Disposition: Partial. |

## Confirmed hardcoded-information classification

| Finding | Classification | Evidence and handling |
|---|---|---|
| Python labels, help text and button captions | UI text | Keep in UI; consider resources only where localization is required. |
| Blazor palette, control styling and spacing in `wwwroot/app.css` | Visual styling | CSS custom properties/design tokens, not SQL. |
| `ProductRegistry` canonical product order and aliases | Existing product identity/routing contract; policy review needed | A contract test is noted in source. Do not expand this list; determine whether it is stable typed identity or changeable master data before altering it. |
| Product/ORB/category choices and defaults | Changeable reference/master data | Python Parquet pipeline and configured .NET Parquet loader are the current sources. Reconcile before replacing them. |
| Local listener, database path, retention and upload limits | Environment configuration | Read from appsettings/configuration; do not move into Domain or CSS. |
| Test fixtures and synthetic browser data | Test fixture | Keep explicit and synthetic; do not seed production operational values. |
| Fixed product links in `NavMenu.razor` | UI route metadata plus a parity gap | Existing route targets are presentation structure. Visibility currently does not follow the active quote’s selected products as Python navigation does. |

This is a scoped classification, not an exhaustive source-wide hardcoding scan.
Stable business invariants, configurable values and accidental literals still
need rule-by-rule review before production readiness.

## Persistence model status

Current code has two distinct SQLite concerns: local autosave snapshots/recovery
and versioned Scheme reference data with EF migrations. Product/ORB reference
data is loaded from configured Parquet files. Progress files retain native and
legacy Python formats. There is no evidence in this audit of a normalized,
transactional quote database with quote versions, member rows, imports and
exports as separate entities.

Do not replace the Parquet pipeline or add operational values to EF migrations.
Before proposing additional SQL tables, reconcile the source inventory and
identify which data is centrally administered versus transactionally owned.
The full proposed model (including products, benefits, availability, quote types,
industries, categories, age bands, commissions, assignments, versions/audit and
quote/member transactions) remains open.

## Verification and next action

The recommended bounded follow-up is to make the Blazor product navigation
reflect the active quote’s selected products while preserving each existing
route and navigation guard. Python reference: `ui/main_window.py` navigation
rebuild/selection flow; Python regression: `tests/test_ui_flows.py`. Candidate
target files are `dotnet/TenderTool.Web/Components/Layout/NavMenu.razor`, a
small navigation projection/refresh mechanism, and focused xUnit tests under
`dotnet/TenderTool.Tests/Navigation/`.

This batch is **not started**. The controller command
`python .migration\tools\tt.py next --phase p3-blazor` refuses to start because
pre-existing `dotnet/` changes are present and no task is in progress. Those
changes must remain untouched. Do not edit controller state or begin the code
batch until the worktree is isolated/clean in a controller-accepted way and the
follow-up task is provisioned. The requested migration-plan file also remains
missing.
