# Tender Tool Product Validation and Dependency Audit (FINAL-2)

## Scope and method

The canonical registries contain **15 products**: `products/__init__.py` and
`dotnet/TenderTool.Domain/Products/ProductRegistry.cs` agree on product codes and
variants. This is a validation/dependency audit, not a rewrite of product rules.
The Python implementation is the reference. Source and tests were traced through the
product registries, product validators, reference data, member rules, rich-detail
editors, validation orchestration, Blazor editors, and CTR writers.

Status definitions follow the FINAL-2 request. `Equivalent` is used only where the
Python and C# observable rules were compared and relevant executable tests exist.
`Missing Python test` / `Missing C# test` identifies a test gap, not an asserted
implementation defect. A value in a choice list is not treated as an extra domain
validation unless the Python validator enforces membership.

### Results

| Measure | Result |
|---|---:|
| Canonical products audited | 15 |
| Shared rule groups recorded | 17 |
| Dependency groups recorded / GLA prerequisite edges | 10 / 6 |
| Product flat-field specifications | 132 |
| Flat numeric specifications / distinct product-field paths | 51 / 47 |
| Numeric rule paths reviewed / classified / unresolved | 115 / 112 / 3 |
| Confirmed signed numeric fields | 0 |
| Numeric paths with unresolved sign/bounds semantics | 3 ORB free-numeric paths |
| C# validation defects found / fixed | 0 / 0 |
| C# presentation mismatches found / fixed | 1 / 1 (shared GIP/TIP Flat-cover rendering) |
| Test methods added / existing test methods extended | 0 / 1 (three render-state assertions) |
| Unresolved business decisions | 3 (waiver gating, CTC requiredness, ORB numeric/export contract) |
| Python/reference export defects and test gaps | 2 behavior groups / 1 Python dependency-test gap |

The 115 numeric-path count treats repeatable age-band rows as one field path. It
includes 47 flat product-field paths, 52 GIP/TIP rich-detail paths, 6 Extended Family
band paths, and 10 ORB numeric paths. The dynamic ORB age-band and FLEX-category lists
can contain multiple rows.

## Product and implementation matrix

The field lists below exclude the common category name. `Default / choices` are
ultimately sourced from product dataclass defaults, `rules/field_defaults.py`, and
`category_fields.parquet` / `category_dropdowns.parquet`; field-specific defaults and
variant metadata are in each listed `products/*.py` module and C# product class.
Numeric bounds and exceptions are in the next section.

| Product | Python fields / validation | Python tests | C# Domain / tests | Blazor editor | Dependency, numeric, and export result |
|---|---|---|---|---|---|
| GLA | `products/gla.py`: pensioner_category, cover_type, benefit_multiple, cover_net_of_tax, include_orb, nra, deferred_retirals, deferred_retirement_age, include_conversion_option, conversion_option_structure, include_waiver, include_cover_to_continue, ctc_definition | `tests/test_selection_variants.py`; age-band integration tests | `Gla.cs`; `GlaTests.cs`, `RulesTests.cs` | GLA benefit editor and `OrbDetailEditor` | Multiple/NRA/deferred/ORB rules audited. CTR category fields use the generic product writer; ORB values are not mapped by either runtime. Conditional stale values other than benefit_multiple can be exported. |
| LSDB | `products/lsdb.py`: cover_type, benefit_multiple, maximum_cover_amount, cover_net_of_tax, include_orb, nra, deferred_retirals, deferred_retirement_age, include_conversion_option, definition_of_disability, waiting_period, reduction_period, include_installments, lsdb_installment_period, allow_backdating | `tests/test_selection_variants.py` | `Lsdb.cs`; `LsdbTests.cs` | LSDB benefit editor and `OrbDetailEditor` | Standalone/Accelerator multiple and deferred defaults differ; Accelerator requires GLA. Installment period is disabled until enabled; its stored value is not blanked by CTR. ORB CTR values are not mapped. |
| CI | `products/ci.py`: product_option, cover_type, benefit_multiple, maximum_cover_amount, include_orb, nra, deferred_retirals, deferred_retirement_age, include_conversion_option, reinstatement_of_gla_cover, reinstatement_period, cover_to_continue | `tests/test_selection_variants.py` | `Ci.cs`; `CiTests.cs` | CI benefit editor and `OrbDetailEditor` | Product-option cap and conversion-option dependency audited. Accelerator requires GLA. ORB values are not mapped; disabled non-multiple and reinstatement-dependent fields remain stored/exportable except locked benefit_multiple. |
| Spouse - GLA | `products/spouse_gla.py`: use_sp_member_data, cover_type, benefit_multiple, maximum_cover, nra, deferred_retirals, deferred_retirement_age, include_conversion_option, include_cover_to_continue, ctc_definition | `tests/test_selection_variants.py` (shared rule evidence) | `SpouseGla.cs`; `SpouseGlaTests.cs` | Shared category benefit editor | Positive maximum-cover floor and configured cap audited. Deferred age and CTC fields are conditional; only locked benefit_multiple is blanked on export. Custom NRA uses the member's GLA-sheet NRA. |
| Spouse - LSDB | `products/spouse_lsdb.py`: cover_type, benefit_multiple, maximum_cover, nra, deferred_retirals, deferred_retirement_age, include_conversion_option, include_cover_to_continue, ctc_definition | `tests/test_selection_variants.py` (shared rule evidence) | `SpouseLsdb.cs`; `SpouseLsdbTests.cs` | Shared category benefit editor | Positive maximum-cover floor and configured cap audited. Custom NRA uses the member's GLA-sheet NRA. Conditional stale values are not specially blanked by CTR. |
| FC | `products/fc.py`: pensioner_category, deferred_retirals, deferred_retirement_age, nra, maximum_no_of_spouses, include_cover_to_continue, paid_up_benefits, death_paid_up_benefits, lsdb_paid_up_benefits, death_and_lsdb_paid_up_benefits, family_unit, primary_insured_person, insured_spouse, child_14_plus, child_6_13, child_2_5, child_under_2, child_stillborn, parents_cover | `tests/test_selection_variants.py`; member/census tests | `Fc.cs`; `FcTests.cs` | FC benefit editor | Per-field master-data bounds and family-unit enablement audited. Parents cover uniquely permits zero. Disabled spouse/child amounts remain stored/exportable. |
| GIP | `products/gip.py`: cover_type, nra, tax_options, escalation_type, escalation_pct, waiting_period, backdating, include_conversion_option, pre_ex_before, pre_ex_after; rich detail in `benefits/benefit_details.py` | `tests/test_selection_variants.py`; `tests/test_age_band_integration.py` | `Gip.cs`; `GipTests.cs`, `GipTipDetailEditorTests.cs` | `/benefits/gip` plus `GipTipDetailEditor` | Flat cover now renders only layer 1 and hides salary-band inputs, matching Python. Rich numeric checks are non-negative with no upper cap. Disabled HCC/waiver detail values are still validated/exported. Waiver percentage enablement requires a decision. |
| TIP | `products/tip.py`: cover_type, nra, tax_options, escalation_type, escalation_pct, waiting_period, backdating, payment_period, pre_ex_before, pre_ex_after; shared GIP/TIP rich detail model | `tests/test_selection_variants.py`; `tests/test_age_band_integration.py` | `Tip.cs`; `TipTests.cs`, `GipTipDetailEditorTests.cs` | `/benefits/tip` plus `GipTipDetailEditor` | Flat-cover layer display fixed as for GIP. The editor preserves the currently stored Extended/HCC values when saving TIP; quote validation and CTR mapping retain the Python behavior. HCC and waiver semantics remain an open decision. |
| Terminal Illness Cover | `products/terminal_illness.py`: cover_type, benefit_multiple, maximum_cover, first_year_of_cover, spread_initial_year_cost, initial_year_cost_spread_already | `tests/test_selection_variants.py` (shared rule evidence) | `TerminalIllness.cs`; `TerminalIllnessTests.cs` | Shared category benefit editor | Requires GLA. Multiple is positive/capped and conditional; maximum cover is positive and capped. |
| Accidental Death | `products/accidental_death.py`: cover_type, benefit_multiple, maximum_cover | `tests/test_selection_variants.py` (shared rule evidence) | `AccidentalDeath.cs`; `AccidentalDeathTests.cs` | Shared category benefit editor | Requires GLA. Positive multiple and maximum-cover caps audited. |
| Accidental Disability | `products/accidental_disability.py`: cover_type, benefit_multiple, maximum_cover | `tests/test_selection_variants.py` (shared rule evidence) | `AccidentalDisability.cs`; `AccidentalDisabilityTests.cs` | Shared category benefit editor | Requires GLA. Positive multiple and maximum-cover caps audited. |
| Dismemberment | `products/dismemberment.py`: cover_type, benefit_multiple, maximum_cover | `tests/test_selection_variants.py` (shared rule evidence) | `Dismemberment.cs`; `DismembermentTests.cs` | Shared category benefit editor | Requires GLA. Positive multiple and maximum-cover caps audited. |
| Spouses & Children's Income Cover | `products/sc_income.py`: cover_type, include_conversion_option, nra, deferred_retirals, deferred_retirement_age, include_cover_to_continue | `tests/test_selection_variants.py` (shared rule evidence) | `ScIncome.cs`; `ScIncomeTests.cs` | Shared category benefit editor | Deferred age is conditional; member-derived spouse/child data and custom NRA are cross-sheet rules. No product-specific monetary numeric path. |
| Education | `products/education.py`: cover_type, benefit_multiple, maximum_cover, nra, deferred_retirals, deferred_retirement_age, include_cover_to_continue; `benefit_multiple` / `maximum_cover` are EAC-only | `tests/test_selection_variants.py` | `Education.cs`; `EducationTests.cs` | Education benefit editor | EAC multiple is a discrete choice; Guardian omits the EAC-only fields. Deferred age and custom NRA audited. |
| Extended Family Cover | `products/extended_family.py`: no flat category fields; rich detail in `benefits/benefit_details.py` | `tests/test_age_band_integration.py`; `tests/test_age_band_validation.py` | `ExtendedFamily.cs`; `ExtendedFamilyTests.cs`, `AgeBandIntegrationTests.cs` | Extended Family detail editor | Parent/family bands have separate inclusive-range checks. UI disables bands on the matching “selected” toggle, but validation/export do not gate on that toggle. |

## Shared rule matrix

| Rule / field | Scope and actual behavior | Source / option / bounds | Python evidence | C# evidence | Result |
|---|---|---|---|---|---|
| `benefit_multiple` | Category-level. Required only when Cover Type is `Multiple`; otherwise disabled and skipped by validation. Valid values are strictly positive and capped; Education EAC additionally uses discrete multiples. | `BENEFIT_MULTIPLE_MAX` reference table and `EDU_BENEFIT_MULTIPLES`. Caps: GLA 10; LSDB 5; CI 3; Spouse GLA 2; Spouse LSDB 2; Terminal Illness 10; Accidental Death 5; Accidental Disability 2; Dismemberment 5; Education 2. | `products/rules.py::check_benefit_multiple`, `check_num_choice`; `tests/test_selection_variants.py::test_data_validation_rules` | `ProductRules.CheckBenefitMultiple`, `CheckNumChoice`; `RulesTests.cs`; product tests | Equivalent |
| Maximum-cover amount | Category-level, optional, but when supplied must be strictly greater than zero. Hard caps are errors; LSDB's cap is a warning. CI cap depends on `product_option`. | `MAX_COVER_CAP` / `CI_MAX_COVER` in category reference data. LSDB 8,500,000 (warn); Spouse GLA 2,000,000; Spouse LSDB 1,000,000; Terminal Illness 45,000,000; Accidental Death 50,000,000; Accidental Disability 5,000,000; Dismemberment 5,000,000; Education 20,000,000. CI: Core/Comprehensive/Extensive 1,750,000; Cancer Protect/Essential/Comprehensive Plus/Extensive Plus 3,000,000. | `products/*.py::validate_fields`; `tests/test_selection_variants.py` cap cases | Matching product validators and `CategoryMasterData`; product-specific C# tests | Equivalent for tested limits; exact cap boundary fixtures are not uniformly present |
| FC amount fields | Category-level. Each field uses category master-data min/max. The implementation uses an exclusive lower bound except `parents_cover`, whose zero floor is inclusive. Zero is invalid for the other zero-minimum amount fields; values above configured maxima fail. | Primary insured person >5,000 and <=100,000; spouse >0 and <=100,000; child 14+ >0 and <=100,000; child 6-13 >0 and <=50,000; child 2-5, under 2, stillborn >0 and <=20,000; parents cover >=0 and <=12,000. | `products/fc.py`; reference bounds in `category_fields.parquet` | `Fc.cs`; `FcTests.ValidationUsesReferenceBoundsAndInclusiveParentsFloor` | Equivalent |
| NRA | Category-level required list membership, not a continuous numeric range. Main products use 55–65 plus `Custom`; GIP/TIP use 55, 60–65 plus `Custom NRA`. Custom is a sentinel; it is not a numeric category value. | `NRA_CHOICES` / `NRA_CHOICES_GIPTIP` from reference data. | `products/rules.py::check_nra`; `rules/category_master_data.py`; shared product tests | `ProductRules.CheckNra`, `CategoryMasterData`; `RulesTests.CheckNraUsesInjectedOptionsAndRecognizesCustomValues` | Equivalent |
| Deferred retirement age | Category-level dependency on `deferred_retirals`. When off, its validator skips it. When on, it is required, must be >= numeric NRA unless NRA is Custom, and must be <=99. There is no separate runtime membership check for the displayed numeric choice list. | Field choices/defaults and bounds from category master data; comparison from shared rule. | `products/rules.py::check_deferred`; `tests/test_selection_variants.py` checks disabled and >99 | `ProductRules.CheckDeferred`; `RulesTests.CheckDeferredSkipsDisabledHandlesCustomNraAndEnforcesAgeBounds`; product tests | Equivalent; values outside the displayed choice list can pass if they satisfy the active cross-field bounds |
| Product availability | Product is selected when it has an allocated category. Terminal Illness, Accidental Death, Accidental Disability, and Dismemberment require GLA. LSDB/CI Accelerator require GLA. The Setup UI disables new selections; persisted invalid states produce validation errors. It does not silently remove existing allocations. | Shared availability rule, no master-data option list. | `rules/product_availability.py`; no focused Python dependency test found | `ProductAvailability.cs`; `ProductAvailabilityTests.cs`; `ValidationTests.cs` | Missing Python test for the dependency graph; implementation matches source |
| Category allocation / variants | Product validation runs for allocated category cells. LSDB/CI Standalone and Accelerator share product codes but have variant-specific fields/defaults; Education Guardian excludes EAC multiple/maximum cover. Variant change does not constitute a product-removal rule. | Python `products/*.py` variants and product registry; C# product registry and reference metadata. | `tests/test_selection_variants.py` covers registry, variant, import and EAC/Guardian visibility | Product-specific tests and registry tests | Equivalent |
| GLA Custom NRA cross-sheet dependency | A member's own NRA is required when the allocated product/category uses Custom NRA; spouse products read that same member's GLA-sheet NRA. The member-level NRA is not range-validated by this rule. | Member sheet / category state; no new dropdown. | `rules/member_data.py::validate_custom_nra`; test coverage is shared with member validation | `MemberData.ValidateCustomNra`; `MemberDataTests.cs`, `ValidationTests.cs` | Equivalent |
| GIP/TIP category fields | Pricing-required choice fields are validated; other text choices are not uniformly runtime-required. Numeric `waiting_period`/NRA use dedicated rules where applicable. | Category master-data lists and defaults. | `products/gip.py`, `products/tip.py`; `tests/test_selection_variants.py` | `Gip.cs`, `Tip.cs`; `GipTests.cs`, `TipTests.cs` | Equivalent where validator rules exist; UI option lists are not extra validators |
| GIP/TIP rich detail choices | Initial disability type / initial period / waiver-included are checked. GIP Extended disability type uses its own list; TIP Extended disability type is not checked. HCC choices are checked for both products. | Detail-field reference lists; waiver/HCC lists in category master data. | `products/rules.py::check_benefit_details`; comments record the TIP HCC business confirmation | `BenefitDetailValidator`; `RulesTests`; `GipTipDetailEditorTests` | Equivalent |
| GIP/TIP rich numeric details | Initial/Extended layer % and salary thresholds, plus-additional %, threshold, overall maximum, waiver values, HCC nominal amount and escalation % are non-negative; zero allowed; no upper bound. Negative values fail. | No TT-confirmed upper caps. Percent inputs are decimals in state; editor displays percentage text. | `products/rules.py::_check_num_nonneg`, `check_benefit_details`; `tests/test_age_band_integration.py` and product rule coverage | `ProductRules.CheckNumNonneg`, `BenefitDetailValidator`; `RulesTests` | Equivalent |
| GIP/TIP Flat cover display | Flat cover shows only the first benefit-percent layer and hides salary bands and later layers; Salary-linked shows the full table. Hidden values remain in detail state and remain subject to the same validation/export as Python. | Controlled by category `cover_type`. | `ui/detail_page.py::_apply_cover_type_gating` | `GipTipDetailEditor.razor`; `GipTipDetailEditorTests` | **C# defect — fixed**; focused component-rendering regression added |
| Waiver percentage dependency | Employer/employee waiver numeric inputs are disabled according to `waiver_pct_specified`, but its configured options are `N/A`, `Same For All`, `As Per Data`, while the gating helper enables only Yes-like values. Thus no configured option enables the inputs. Validation remains non-negative regardless. | `WAIVER_PCT_SPECIFIED` reference options. | `ui/detail_page.py::_apply_giptip_gating`; `check_benefit_details` | `GipTipDetailEditor.IsEnabled`; `BenefitDetailValidator` | Requires business decision; no code change |
| HCC disabled fields | HCC payment/amount/escalation fields are disabled when Include HCC is No. Their choice and numeric values are nevertheless validated and mapped to CTR regardless of Include. Values are retained, not cleared. | `YES_NO`, HCC payment/type/escalation master data. | `ui/detail_page.py::_apply_giptip_gating`; `check_benefit_details`; `_GIP_BD` / `_TIP_BD` | `GipTipDetailEditor.razor`; `BenefitDetailValidator`; `CtrBenefitDetailReader` | Python defect under the locked/inapplicable export requirement; C# intentionally unchanged pending resolution |
| Extended Family bands | Parent and family start/end ages are required for populated rows, non-negative whole numbers, start <= end; cover is required, numeric, non-negative (zero is allowed); inclusive overlap fails; gaps are allowed; blank trailing rows are ignored, interrupted rows fail. | Shared age-band validator. | `rules/age_band_validation.py`; `tests/test_age_band_validation.py`, `tests/test_age_band_integration.py` | `AgeBandValidation.cs`, `AgeBandIntegration.cs`; `AgeBandIntegrationTests.cs` | Equivalent |
| Extended Family conditional bands | The Python UI's `Ext Parents selected` / `Ext Other Fam selected` toggles disable their corresponding distribution field and table. Existing rows are not cleared; validator and export still inspect/write both band lists when the toggle is No. | Rich detail and selected flags. | `ui/detail_page.py::_apply_extfc_gating`, `validate_extfc_bands`, `_EXTFC_BD` | `ExtendedFamilyDetailEditor.razor`, `AgeBandIntegration`, `CtrBenefitDetailReader` | Python defect under locked/inapplicable export requirement; C# unchanged pending resolution |
| ORB dropdowns and conditional dependencies | Include ORB No/unset skips ORB choice-field validation; `rand_or_multiple` controls five numeric-dropdown choices; Age Definition controls specified date fields; Benefit Structure controls FLEX-only dropdown fields/sections. Invalid conditional dropdown values are cleared when the controlling option changes. | `orb_master_data.parquet` and category reference data; no hardcoded business options. | `orb_card.py::_apply_orb_gating`, `_refresh_conditional_combo`; `products/rules.py::check_orb_fields` | `OrbDetailEditor`, `OrbDetailEditor.razor`, `ProductRules.CheckOrbFields`; ORB editor tests | Equivalent for dropdown validation and clearing |
| ORB age bands | Thresholds may be decimal; blank trailing rows allowed; negative thresholds, interrupted rows, duplicates, and descending values fail. Zero is allowed; no maximum/required band count is enforced by validation. The age-band validator still runs when Include ORB is No. | `orb_details.py`; shared age-band validator. | `tests/test_age_band_validation.py`, `tests/test_age_band_integration.py` | `AgeBandValidation`, `AgeBandIntegrationTests.cs` | Equivalent; validation while ORB is inactive is a Python behavior requiring confirmation |
| ORB free numeric fields | `max_level_change`, `max_voluntary_flex`, and FLEX category multiples have no confirmed minimum, maximum, or sign rule in Python. They are not validated. Age-band start ages are separately non-negative and strictly increasing. | `orb_master_data.py` / `orb_master_data.parquet`; Open Item #3. | `products/rules.py::check_orb_fields`; no focused numeric-free Python boundary test found | `ProductRules.CheckOrbFields`; no focused numeric-free C# boundary test found | Requires business decision for 3 numeric paths; do not infer signed acceptance from no validation |
| CTC definition | `check_ctc` / `CheckCtc` exist but have no product-validator call sites. `ctc_definition` is enabled by `include_conversion_option`; `include_cover_to_continue = Yes` does not independently require it. | `products/rules.py::check_ctc`; GLA/spouse field specs. | `GlaTests.ChoiceFieldsAreNotValidatedWhenDisabledAndCtcIsNotRequiredByCtcFlag`; `RulesTests.CheckCtcRequiresNonblankDefinitionOnlyWhenEnabled` tests helper in isolation | `CheckCtc` has no active product-validator call site | Requires business decision; current cross-runtime behavior matches Python |
| CTR conditional value handling | Locked `benefit_multiple` is emitted blank in both writers. Other disabled flat fields and disabled GIP/TIP / Extended Family detail fields retain and can export their stored values. ORB CatInput rows are typed placeholders; ORB rating values are not mapped in Python or C#. | Python `dataio/ctr_export.py::_flat_field_cell`, `_benefit_detail_cell`, `_write_orb_block`; C# `CtrFieldValues.IsLockedMultiple`, `CtrBenefitDetailReader`, `CtrOrbBlockWriter`. | `tests/test_ctr_branches.py`, `tests/test_golden.py`; rich detail mapping in `ctr_export.py` | `CtrCatinputWriterTests`, CTR writer/detail tests | Python defect for stale inapplicable values; ORB export is unimplemented in both and needs a scope/behavior decision |
| Quote type | No product validation dependency found. Quote type affects quote-level Doer/Checker/reference choices, not the audited product numeric/product dependency rules. | Scheme master/reference data. | Scheme validation and reference-data tests | Scheme domain/application tests | Equivalent; no product-specific quote-type dependency found |

## Conditional / stale-state semantics

| Controller | Dependent field(s) | UI behavior | Validation after controller disables field | CTR after controller disables field |
|---|---|---|---|---|
| `cover_type != Multiple` | `benefit_multiple` across applicable products | Disabled | Skipped | Explicitly blanked (Python and C#) |
| `deferred_retirals = No` | `deferred_retirement_age` | Disabled | Deferred rule skipped | Stored/default value can still be emitted |
| `include_conversion_option = No` | GLA conversion structure / CTC definitions and spouse CTC definitions | Disabled | Choice validator skips disabled text fields | Stored/default value can still be emitted |
| `include_installments = No` | LSDB installment period | Disabled | Choice validator skips disabled field | Stored/default value can still be emitted |
| CI `product_option = Cancer_Protect` | `include_conversion_option` | Disabled | Choice validation skips disabled field | Stored value can still be emitted |
| CI `reinstatement_of_gla_cover = No` | Reinstatement period | Disabled | Choice validation skips disabled field | Stored value can still be emitted |
| FC family unit | Spouse and child amounts | Disabled as family-unit options do not apply | Amount checks still run for configured values | Stored/default values can still be emitted |
| GIP/TIP `waiver_pct_specified` | Employer / employee waiver | Disabled for all current configured choices | Non-negative checks still run | Values are mapped |
| GIP `hcc.include = No` | HCC details | Disabled | HCC choice and numeric checks still run | Values are mapped |
| Extended Family selected flags | Distribution availability and corresponding bands | Disabled in the editor | Both band arrays are still validated | Both band arrays are mapped |
| ORB `include_orb = No` | ORB detail sections | Hidden | Dropdown validation skips; ORB age-band validation still runs | ORB values are currently not mapped |
| ORB `rand_or_multiple`, `age_definition`, `benefit_structure` | Conditional dropdowns / specified dates / FLEX fields | Disabled, hidden, or section-hidden; invalid dependent dropdown choices clear | Choice validation is gated to current visible/valid selections; numeric-free paths have no rule | ORB values are currently not mapped |

Python and C# generally preserve dependent values rather than clearing them. The
explicit exception is invalid ORB conditional-dropdown selections, which both editors
clear when the new option group no longer contains the old value. The locked
`benefit_multiple` CTR blanking is also explicit in both writers. The remaining stale
export behavior is **not silently changed** here because it conflicts with Python
reference behavior and the FINAL-2 instruction to classify Python defects before
changing C#.

## Product dependency chains and variants

| Chain / dependency | State transition | Python behavior | C# behavior | Result |
|---|---|---|---|---|
| GLA prerequisite | Removing the last GLA allocation while GLA-dependent products/variants remain | Setup prevents newly selecting dependent products/Accelerators; persisted/imported invalid state returns validation issues; does not auto-remove dependents | Setup disables dependent selections; quote validation returns dependency issues; does not auto-remove dependents | Equivalent; Python dependency test gap |
| GLA -> LSDB Accelerator | Select accelerator with no allocated GLA | Unavailable in Setup; validation reports `LSDB Accelerator requires GLA.` | Same | Equivalent |
| GLA -> CI Accelerator | Select accelerator with no allocated GLA | Unavailable in Setup; validation reports `CI Accelerator requires GLA.` | Same | Equivalent |
| GLA -> Terminal Illness / Accidental Death / Accidental Disability / Dismemberment | Allocate dependent product with no GLA | Unavailable in Setup; imported/persisted state reports `<product> requires GLA.` | Same | Equivalent |
| Category allocation | Select product but allocate no categories | Quote validation warns that selected product covers no category | Same rule in quote validation | Equivalent |
| LSDB / CI variant | Change Standalone / Accelerator | Variant-specific fields, defaults, and GLA prerequisite applied; selected state is not silently discarded | Same field/reference model and availability rule | Equivalent |
| Education variant | Change EAC / Guardian | Guardian omits multiple/maximum cover; shared NRA/deferred fields remain | Same | Equivalent |
| Custom NRA | Select Custom at category level | Requires member NRA for allocated categories; spouse value is sourced from member GLA sheet | Same member-level rule | Equivalent |
| Quote type | Change quote type after product configuration | No product-field validator dependency found; quote-level reference selections remain their own concern | Same | No product dependency rule identified |

Dependency tests exist in C# (`ProductAvailabilityTests.cs`,
`QuoteValidationInputContractTests.cs`) but no focused Python dependency test was
found in `tests/`. The transitive chain is simple (a single GLA prerequisite), but the
Python result should be added to the reference suite.

## Boundary and numeric-sign audit

| Field group | Classification | Negative | Zero | Decimal / integer | Bounds and boundary evidence |
|---|---|---|---|---|---|
| Benefit multiples | C — positive; category list/cap applies | Invalid | Invalid | Decimal where allowed; Education choices are discrete | `0 < value <= reference cap`; checked in shared/product rule tests |
| Maximum cover amounts | B/C — non-negative floor with exclusive zero by default | Invalid | Invalid if supplied | Decimal | Optional when absent; max-cap error or LSDB warning. FC-specific strict minimums are listed above |
| FC `parents_cover` | B — non-negative | Invalid | Valid | Decimal | `0 <= value <= 12,000` |
| FC other cover amounts | C — positive within field bounds | Invalid | Invalid | Decimal | Lower bound is exclusive in the current Python and C# rule contract |
| NRA | E/F — integer-valued selection, not range | Invalid unless in list | Not an option | Integer choices plus Custom text sentinel | Main list 55–65 + Custom; GIP/TIP list 55 and 60–65 + Custom NRA |
| Deferred retirement age | F — integer age, conditional | Invalid when below numeric NRA; Custom bypasses comparison | Invalid when active and below NRA | Integer field | Required when enabled; >=NRA; <=99. Displayed list is not independently checked by the active validator |
| FC spouse count | E — integer/count, option list | UI/master-data selection controls value; no separate sign rule established in Python validator | Not a listed option | Integer | Options are reference-sourced (`FC_MAX_SPOUSES`); C# test covers invalid 3 |
| GIP/TIP layer percentages, thresholds, waiver/HCC numeric values | B — non-negative, no upper limit | Invalid | Valid | Decimal | No upper cap established by Python reference; C# shared negative test |
| Extended Family ages | F — non-negative integer ages | Invalid | Valid | Whole ages required | Inclusive ranges; start <= end; overlaps invalid; gaps allowed |
| Extended Family cover | B — non-negative amount | Invalid | Valid | Decimal | Required for populated band rows; no upper cap in the shared age-band validator |
| ORB age thresholds | F — non-negative ordered age threshold | Invalid | Valid | Decimal allowed | Strictly increasing; no maximum and no mandatory threshold |
| ORB conditional dropdown numeric fields / increments | D — discrete reference options | Not accepted unless the signed value is actually in the option list | Depends on list | Decimal option matching is tolerant of float representation | Five conditional dropdown paths; no inferred generic `min=0` |
| ORB `max_level_change`, `max_voluntary_flex`, FLEX multiples | G — no validated bounds; sign semantics unresolved | Not currently rejected by Python/C# | Not rejected | Decimal/free numeric | No confirmed business min/max; requires business decision |
| Member salary and age rules | B/F — shared census rules, not product category fields | Invalid | Salary zero invalid | Salary decimal; age derived from DOB | Shared reference tests exercise age 15/75 and salary 1,000/10,000,000 thresholds |

No product field was proven to accept signed values as a business rule. The three
unbounded ORB numeric paths are **not** counted as signed-valid: absence of validation
does not establish that negatives are intended. No general `min="0"` or unsigned
restriction was found in the shared Blazor benefit field; category numeric inputs use
text/inputmode or reference-controlled options, and business bounds remain in Domain.

## CTR / persistence evidence and gaps

- Python flat category export uses field metadata/default handling and explicitly
  blanks a locked `benefit_multiple`. C# has the same special case in
  `CtrFieldValues.IsLockedMultiple`.
- Python and C# map GIP/TIP and Extended Family detail fields. Existing tests assert
  representative GIP and Extended Family values, and Python's golden/branch tests
  cover the reference output.
- C# has state persistence/reopen coverage for GIP/TIP detail values, and C# has
  writer tests, but no single end-to-end test covers configured value -> save ->
  reopen -> CTR for every canonical product.
- Neither Python nor C# maps ORB rating values to CatInput rows. `CtrOrbBlockWriter`
  emits typed placeholders; Python `_write_orb_block` documents that the ORB mapping
  is not implemented. This is data-loss risk if users expect current ORB detail to
  appear in CTR and is not claimed as equivalent functional export.
- Disabled/inapplicable flat and rich-detail values other than locked
  `benefit_multiple` can remain in CTR output. This matches the current Python writer,
  but conflicts with the explicit locked/inapplicable export safety requirement.

## Product-by-product completion gate

| Product | Rules audited | Dependencies audited | Numeric semantics audited | Export checked | Defects found | Defects fixed | Remaining ambiguity |
|---|---|---|---|---|---|---|---|
| GLA | Yes | Yes | Yes | Mapping inspected; ORB value flow absent | ORB export gap (Python) | 0 | ORB export and inactive-field blanking |
| LSDB | Yes | Yes | Yes | Mapping inspected; ORB value flow absent | ORB export gap (Python) | 0 | ORB export, variant storage, stale installment/deferred values |
| CI | Yes | Yes | Yes | Mapping inspected; ORB value flow absent | ORB export gap (Python) | 0 | ORB export, product-option transition, stale dependent fields |
| Spouse - GLA | Yes | Yes | Yes | Category mapping inspected | 0 | 0 | CTC requirement and stale disabled values |
| Spouse - LSDB | Yes | Yes | Yes | Category mapping inspected | 0 | 0 | CTC requirement and stale disabled values |
| FC | Yes | Yes | Yes | Category mapping inspected; FC amounts tested | 0 | 0 | Disabled family-unit values may export stale |
| GIP | Yes | Yes | Yes | Rich detail mapping tested | Flat-layer presentation defect | 1 | Waiver gating; disabled HCC/waiver validation/export |
| TIP | Yes | Yes | Yes | Rich detail mapping inspected; persistence tested | Flat-layer presentation defect | 1 | Waiver/HCC UI and disabled detail semantics |
| Terminal Illness Cover | Yes | Yes | Yes | Category mapping inspected | 0 | 0 | Conditional stale values outside benefit_multiple |
| Accidental Death | Yes | Yes | Yes | Category mapping inspected | 0 | 0 | No per-product full persistence/export test |
| Accidental Disability | Yes | Yes | Yes | Category mapping inspected | 0 | 0 | No per-product full persistence/export test |
| Dismemberment | Yes | Yes | Yes | Category mapping inspected | 0 | 0 | No per-product full persistence/export test |
| Spouses & Children's Income Cover | Yes | Yes | Yes | Category mapping inspected | 0 | 0 | Disabled deferred age and member-derived values |
| Education | Yes | Yes | Yes | Category mapping inspected | 0 | 0 | No per-product full persistence/export test |
| Extended Family Cover | Yes | Yes | Yes | Rich detail mapping tested | Inactive band validation/export (Python) | 0 | Whether “No” should ignore/blank saved bands |

## Open findings (C# left unchanged)

1. **Python defect — conditional values can leak into CTR.** Python and C# blank
   locked `benefit_multiple`, but other fields made disabled by controllers can retain
   and export old/default values. Resolve expected output semantics in Python/reference
   first; C# was not changed to diverge.
2. **Python defect — disabled rich-detail state is still acted on.** HCC values under
   Include=No and Extended Family bands under selected=No remain validated/exported.
   ORB age-band checks also run when Include ORB=No. Decide whether the controlling
   option makes these values inapplicable before changing C#.
3. **Requires business decision — waiver percentage inputs.** Current master-data
   choices (`N/A`, `Same For All`, `As Per Data`) do not contain a Yes-like value, but
   both UIs enable the employer/employee inputs only for Yes-like values. Current
   behavior makes these inputs permanently disabled.
4. **Requires business decision — CTC requiredness.** `check_ctc` / `CheckCtc` are
   present but not invoked by product validators. The current GLA test explicitly
   exercises that CTC is not required by the CTC flag; do not enable this rule without
   confirming intended business behavior.
5. **Requires business decision — ORB sign/range and CTR contract.** Three numeric-free
   paths have no confirmed sign or range; ORB fields are not mapped into CTR by either
   runtime. Determine the approved contract and source layout before implementation.
6. **Missing Python test — product dependency graph.** C# has product availability
   tests, but the Python suite has no focused test for all GLA-dependent products and
   accelerator chains.

## Field-level defaults and option metadata

This inventory was read from the live Python `products.PRODUCTS` registry after
reference data loaded successfully. The default is the resolved value from
`product.new_for(variant)`, not a guessed Razor default. Choice counts are
reference-sourced counts; the actual allowed values remain in the field's
`CMD.options(...)` binding and `category_dropdowns.parquet`, not duplicated here.
`gate=enabled` is detailed by controller in the dependency tables above. Fields
without a listed choice count are not choice fields.

| Product | Field: kind / resolved default / choice count / variant / gate |
|---|---|
| GLA | `pensioner_category:bool/false`; `cover_type:text/Multiple/3`; `benefit_multiple:num-float/3/enabled`; `cover_net_of_tax:bool/false`; `include_orb:text/No/5`; `nra:num-int/65/12`; `deferred_retirals:bool/false`; `deferred_retirement_age:num-int/70/40/enabled`; `include_conversion_option:bool/false`; `conversion_option_structure:text/Retirement and Withdrawal/2/enabled`; `include_waiver:bool/false`; `include_cover_to_continue:bool/false`; `ctc_definition:text/Other disability/3/enabled` |
| LSDB | `cover_type:text/Multiple/3`; `benefit_multiple:num-float/3/accelerator/enabled`; `benefit_multiple:num-float/2/standalone/enabled`; `maximum_cover_amount:num-float/8,500,000/accelerator`; `maximum_cover_amount:num-float/8,500,000/standalone`; `cover_net_of_tax:bool/false`; `include_orb:text/No/5`; `nra:num-int/65/12`; `deferred_retirals:bool/false`; `deferred_retirement_age:num-int/75/40/accelerator/enabled`; `deferred_retirement_age:num-int/70/40/standalone/enabled`; `include_conversion_option:bool/false`; `definition_of_disability:text/Own or Similar/4`; `waiting_period:num-int/6/5`; `reduction_period:text/Income Tapering/6`; `include_installments:bool/false`; `lsdb_installment_period:text/40/6/enabled`; `allow_backdating:bool/false` |
| CI | `product_option:text/Core/7`; `cover_type:text/Multiple/3`; `benefit_multiple:num-float/2/enabled`; `maximum_cover_amount:num-float/1,750,000/accelerator`; `maximum_cover_amount:num-float/1,750,000/standalone`; `include_orb:text/No/5`; `nra:num-int/65/12`; `deferred_retirals:bool/false`; `deferred_retirement_age:num-int/70/40/enabled`; `include_conversion_option:bool/false/enabled`; `reinstatement_of_gla_cover:bool/false`; `reinstatement_period:text/30 days/4/standalone/enabled`; `reinstatement_period:text/30 days/6/accelerator/enabled`; `cover_to_continue:bool/false/accelerator` |
| Spouse - GLA | `use_sp_member_data:bool/false`; `cover_type:text/Multiple/3`; `benefit_multiple:num-float/2/enabled`; `maximum_cover:num-float/2,000,000`; `nra:num-int/65/12`; `deferred_retirals:bool/false`; `deferred_retirement_age:num-int/70/40/enabled`; `include_conversion_option:bool/false`; `include_cover_to_continue:bool/false`; `ctc_definition:text/Other disability/3/enabled` |
| Spouse - LSDB | `cover_type:text/Multiple/3`; `benefit_multiple:num-float/2/enabled`; `maximum_cover:num-float/1,000,000`; `nra:num-int/65/12`; `deferred_retirals:bool/false`; `deferred_retirement_age:num-int/70/40/enabled`; `include_conversion_option:bool/false`; `include_cover_to_continue:bool/false`; `ctc_definition:text/Other disability/3/enabled` |
| FC | `pensioner_category:bool/false`; `deferred_retirals:bool/false`; `deferred_retirement_age:num-int/70/40/enabled`; `nra:num-int/65/12`; `maximum_no_of_spouses:num-int/1/2`; `include_cover_to_continue:bool/false`; `paid_up_benefits:bool/false`; `death_paid_up_benefits:bool/false`; `lsdb_paid_up_benefits:bool/false`; `death_and_lsdb_paid_up_benefits:bool/false`; `family_unit:text/Member, Spouse & Child/4`; `primary_insured_person:num-float/40,000`; `insured_spouse:num-float/40,000/enabled`; `child_14_plus:num-float/40,000/enabled`; `child_6_13:num-float/20,000/enabled`; `child_2_5:num-float/10,000/enabled`; `child_under_2:num-float/10,000/enabled`; `child_stillborn:num-float/10,000/enabled`; `parents_cover:num-float/0` |
| GIP | `cover_type:text/Flat/2`; `nra:num-int/65/8`; `tax_options:text/Apply net-of-tax maximum/3`; `escalation_type:text/Escalation: smaller of CPI and/4`; `escalation_pct:text/0/26`; `waiting_period:text/6 months/14`; `backdating:text/none/13`; `include_conversion_option:bool/false`; `pre_ex_before:text/6 months/4`; `pre_ex_after:text/12 months/4` |
| TIP | `cover_type:text/Flat/2`; `nra:num-int/65/8`; `tax_options:text/Apply net-of-tax maximum/3`; `escalation_type:text/Escalation: smaller of CPI and/4`; `escalation_pct:text/0/26`; `waiting_period:text/6 months/14`; `backdating:text/none/13`; `payment_period:text/12 months/30`; `pre_ex_before:text/6 months/4`; `pre_ex_after:text/12 months/4` |
| Terminal Illness Cover | `cover_type:text/Set equal to GLA Cover/3`; `benefit_multiple:num-float/2/enabled`; `maximum_cover:num-float/45,000,000`; `first_year_of_cover:bool/false`; `spread_initial_year_cost:bool/false`; `initial_year_cost_spread_already:bool/false` |
| Accidental Death | `cover_type:text/Multiple/3`; `benefit_multiple:num-float/2/enabled`; `maximum_cover:num-float/50,000,000` |
| Accidental Disability | `cover_type:text/Multiple/3`; `benefit_multiple:num-float/2/enabled`; `maximum_cover:num-float/5,000,000` |
| Dismemberment | `cover_type:text/Multiple/3`; `benefit_multiple:num-float/2/enabled`; `maximum_cover:num-float/5,000,000` |
| Spouses & Children's Income Cover | `cover_type:text/Cover in member data/1`; `include_conversion_option:bool/false`; `nra:num-int/65/12`; `deferred_retirals:bool/false`; `deferred_retirement_age:num-int/70/40/enabled`; `include_cover_to_continue:bool/false` |
| Education | `cover_type:text/Multiple/2/eac`; `cover_type:text/Guardian/1/guardian`; `benefit_multiple:num-float/0.5/4/eac/enabled`; `maximum_cover:num-float/20,000,000/eac`; `nra:num-int/65/12`; `deferred_retirals:bool/false`; `deferred_retirement_age:num-int/70/40/enabled`; `include_cover_to_continue:bool/false` |
| Extended Family Cover | No flat category fields; rich detail is `ext_other_fam_selected`, `ext_parents_selected`, `proportion_males` (read-only), `average_annual_salary` (read-only), `extended_parent_dist_available`, `extended_family_dist_available`, `parent_bands[]`, and `family_bands[]`. Band rows are sparse lists; no default non-empty age band is introduced. |

The applicable numeric rule, requiredness, conditional behavior, and min/max are
defined by the rule group in the shared rule and boundary tables. In particular,
`choices` on a numeric field do not automatically imply a runtime range validator;
the exact validator call site is recorded above.

## Product-by-product completion gate

“CTR traced” means the product's Python and C# mapping was inspected through the
shared writer and its available focused tests; it does not claim an end-to-end
save/reopen/export test for every single product/conditional-field combination.
Known export edge cases are explicitly listed in the remaining-ambiguity column.

| Product | Rules audited | Dependencies audited | Numeric semantics audited | Export checked | Defects found / fixed | Remaining ambiguity |
|---|---|---|---|---|---|---|
| GLA | Yes | Yes: Multiple, deferred age, CTC, ORB | Yes; ORB free-numeric bounds unresolved | Shared CTR mapping traced | 0 validation; 1 shared presentation defect fixed with GIP/TIP | ORB bounds/export; CTC flag requiredness; stale conditional fields |
| LSDB | Yes | Yes: GLA prerequisite for Accelerator, Multiple, deferred age, installments, ORB | Yes; ORB free-numeric bounds unresolved | Shared CTR mapping traced | 0 validation | ORB bounds/export; Python dependency test absent; conditional stored values |
| Critical Illness | Yes | Yes: GLA prerequisite for Accelerator, option-dependent cap, deferred/reinstatement | Yes; ORB free-numeric bounds unresolved | Shared CTR mapping traced | 0 validation | ORB bounds/export; conditional stored values |
| Spouse - GLA | Yes | Yes: Multiple, deferred age, GLA-sheet custom NRA, CTC | Yes | Shared CTR mapping traced | 0 validation | CTC flag requiredness; conditional stored values |
| Spouse - LSDB | Yes | Yes: Multiple, deferred age, GLA-sheet custom NRA | Yes | Shared CTR mapping traced | 0 validation | Conditional stored values |
| Family Cover | Yes | Yes: deferred age and family-unit spouse/child gates | Yes | Shared CTR mapping traced | 0 validation | Disabled spouse/child values remain stored/exportable |
| GIP | Yes | Yes: Flat/Salary-linked display, deferred, waiver, HCC | Yes; rich details non-negative; no confirmed upper cap | Shared CTR mapping traced; rich-detail writer tests inspected | 1 shared presentation mismatch fixed; 0 validation | Waiver option/gate mismatch; HCC/waiver disabled values validated/exported |
| TIP | Yes | Yes: Flat/Salary-linked display, deferred, waiver, HCC | Yes; rich details non-negative; no confirmed upper cap | Shared CTR mapping traced; rich-detail writer tests inspected | 1 shared presentation mismatch fixed; 0 validation | Waiver option/gate mismatch; HCC/waiver disabled values validated/exported |
| Terminal Illness Cover | Yes | Yes: GLA prerequisite, Multiple | Yes | Shared CTR mapping traced | 0 validation | Conditional stale values |
| Accidental Death | Yes | Yes: GLA prerequisite, Multiple | Yes | Shared CTR mapping traced | 0 validation | Conditional stale values |
| Accidental Disability | Yes | Yes: GLA prerequisite, Multiple | Yes | Shared CTR mapping traced | 0 validation | Conditional stale values |
| Dismemberment | Yes | Yes: GLA prerequisite, Multiple | Yes | Shared CTR mapping traced | 0 validation | Conditional stale values |
| Spouses & Children's Income Cover | Yes | Yes: deferred age and member-derived cross-sheet values | Yes; no product-specific monetary numeric path | Shared CTR mapping traced | 0 validation | Conditional stale values |
| Education | Yes | Yes: EAC/Guardian variant gates, deferred age | Yes; EAC multiple is discrete | Shared CTR mapping traced | 0 validation | No confirmed product-specific discrepancy |
| Extended Family Cover | Yes | Yes: parent/family selected toggles and band inputs | Yes; integer ages and non-negative cover | Shared CTR mapping traced; age-band integration tests inspected | 0 validation | Disabled bands remain validated/exported when selection is No |

## Verification record

| Verification | Result |
|---|---|
| Focused GIP/TIP component render tests | 3 passed, 0 failed |
| Focused product/dependency/numeric/CTR tests | 34 passed, 0 failed |
| Changed-code standards gate | PASS; 0 errors, 0 warnings |
| `dotnet build dotnet/TenderTool.sln` | Passed; 0 warnings, 0 errors |
| `dotnet test dotnet/TenderTool.sln` | 1,057 passed, 0 skipped, 0 failed |
| `python -m tests.run_tests` | 187 passed, 0 skipped, 0 failed |
| Browser smoke verification | Overview, `/benefits/gip`, and `/setup` rendered with expected shell/navigation and empty-state content; no end-to-end product state was imported |

Focused commands:

```powershell
dotnet test dotnet/TenderTool.sln --no-restore --filter "FullyQualifiedName~GipTipDetailEditorTests"
dotnet test dotnet/TenderTool.sln --no-restore --filter "FullyQualifiedName~ProductAvailabilityTests|FullyQualifiedName~RulesTests|FullyQualifiedName~CtrExportTests|FullyQualifiedName~CtrBenefitDetailReaderTests|FullyQualifiedName~CtrCatinputWriterTests|FullyQualifiedName~AgeBandIntegrationTests|FullyQualifiedName~GipTipDetailEditorTests"
python .migration/tools/code_standards.py --baseline --changed-since e803035
```

The browser check confirms route/render health only. Flat-cover conditional rendering
is covered by the focused HtmlRenderer assertions; CTR state-transition coverage is
shared-path/source-trace evidence, not an exhaustive product-by-product round trip.

## FINAL-3 — Conditional state, persistence and CTR evidence

This addendum resolves the conditional-state/export backlog above with executable
Python-reference and C# tests. It does not repeat the 15-product validation audit.
The tests use distinctive values, save and reopen both runtimes' state, and inspect
the generated `CatInput-Save` workbook cells. For flat fields with no CatInput
mapping, the evidence explicitly records that no cell is produced.

Evidence sources:

- Python/PySide reference and workbook tests:
  `tests/test_final3_conditional_roundtrips.py`
- C# persistence and cell-level export tests:
  `dotnet/TenderTool.Tests/Import/Final3FlatConditionalRoundTripTests.cs` and
  `dotnet/TenderTool.Tests/Import/Final3RichConditionalRoundTripTests.cs`
- C# dependency export gate tests:
  `dotnet/TenderTool.Tests/Import/CtrDownloadTests.cs`
- Browser smoke checks used the actual local Blazor application with temporary
  synthetic category allocations; no production member data was loaded.

`State after reopen` reports the persisted value, not just the rendered value.
`CTR result` gives the actual C# writer result and, where applicable, the precise
CatInput row/column. Python results come from the corresponding exported workbook
or PySide widget check. Dependency probes intentionally do not save state; those
rows say so rather than imply a persistence test.

| Product | Controlling field | Dependent field | Value before | Action | State after | State after reopen | CTR result | Python result | Parity |
|---|---|---|---|---|---|---|---|---|---|
| GLA, LSDB, CI, Spouse GLA, Spouse LSDB, Terminal Illness, Accidental Death, Accidental Disability, Dismemberment | `cover_type` | `benefit_multiple` | 7.25 | Change cover type from Multiple to another allowed type | 7.25 retained; editor field disabled | 7.25 retained | No value in the product's CatInput `benefit_multiple` cell | Same retained state; CatInput cell blank | Equivalent |
| Family Cover | `family_unit` | Spouse and child cover amounts | 53,210; 41,234; 32,109; 12,345; 11,234; 10,123 | Change family unit from Member, Spouse & Child to Member | Values retained; spouse/child inputs disabled | All six values retained | CatInput row 4, columns 148–153 contain all six values | Same values and cells | Equivalent |
| GLA | `deferred_retirals` | `deferred_retirement_age` | 99 | Turn deferred retirals off | 99 retained; field disabled | 99 retained | CatInput row 4, column 26 contains 99 | Same state and cell | Equivalent |
| Spouse GLA | `deferred_retirals` | `deferred_retirement_age` | 99 | Turn deferred retirals off | 99 retained; field disabled | 99 retained | No CatInput mapping exists | Same state; no corresponding cell | Equivalent; field is unmapped |
| Spouses & Children's Income Cover | `deferred_retirals` | `deferred_retirement_age` | 99 | Turn deferred retirals off | 99 retained; field disabled | 99 retained | No CatInput mapping exists | Same state; no corresponding cell | Equivalent; field is unmapped |
| GLA | `include_conversion_option` | `ctc_definition` | `Synergy 1 yr payout` | Turn conversion off while CTC is included | Definition retained; selector disabled | Definition retained | CatInput row 4, column 31 contains the selected definition | Same value in the exported cell | Equivalent |
| Spouse GLA | `include_conversion_option` | `ctc_definition` | `Synergy 1 yr payout` | Turn conversion off while CTC is included | Definition retained; selector disabled | Definition retained | CatInput row 4, column 68 contains the selected definition | Same value in the exported cell | Equivalent |
| GLA and Spouse GLA | CTC included; no definition chosen | `ctc_definition` | Empty | Keep conversion off and CTC included | Empty; no required-field validation error | Empty | CatInput row 5 uses the template default `Other disability`; row 4 remains empty | Same validation result and template fallback | Equivalent |
| LSDB | `include_installments` | `lsdb_installment_period` | 60 | Turn installments off | 60 retained; selector disabled | 60 retained | Existing period cell contains `60` | Same state and cell | Equivalent |
| CI | `product_option` | `include_conversion_option` | True | Change to a product option that disables conversion | True retained; field disabled | True retained | Existing conversion cell remains `Yes` | Same retained state and exported value | Equivalent |
| CI | `reinstatement_of_gla_cover` | `reinstatement_period` | 60 days | Turn reinstatement off | Period retained; selector disabled | Period retained | Existing period cell contains `60 days` | Same state and cell | Equivalent |
| GIP | `waiver_pct_specified` | Employer/employee waiver percentages | 21.25%; 8.75% | Set waiver specification to N/A | Both values retained; inputs disabled | Values retained | CatInput row 4: columns 180–181 = 21.25, 8.75; column 240 = N/A | Same values and cells; PySide controls disabled without clearing | Equivalent |
| GIP | `hcc.include` | HCC payment period, type, amount and escalation | No; 24 months; 45,678.25; 2.5% | Set Include HCC waiver to No | Values retained; HCC controls disabled | Values retained | CatInput row 4: columns 192, 193, 195 contain No, 24, 45,678.25 | Same values and cells; PySide controls disabled without clearing | Equivalent |
| TIP | `waiver_pct_specified` | Employer/employee waiver percentages | 13.5%; 6.25% | Set waiver specification to N/A | Values retained; inputs disabled | Values retained | CatInput row 4: columns 222–223 = 13.5, 6.25; column 242 = N/A | Same values and cells; PySide controls disabled without clearing | Equivalent |
| TIP | `hcc.include` | HCC payment period, type, amount and escalation | No; 36 months; 32,109.75; 1.75% | Set Include HCC waiver to No | Values retained; controls disabled | Values retained | CatInput row 4: columns 234, 235, 237 contain No, 36, 32,109.75 | Same values and cells; PySide controls disabled without clearing | Equivalent |
| Extended Family Cover | `ExtParentsSelected` | Parent distribution and bands | No; distribution Yes; band 30–64 / 12,345 | Set parents selected to No | Distribution and bands retained; controls disabled | Values retained | CatInput row 4: columns 245, 249, 251 contain No, Yes, `30, 64, 12345` | Same values and cells; PySide controls disabled without clearing | Equivalent |
| Extended Family Cover | `ExtOtherFamSelected` | Extended-family distribution and bands | No; distribution Yes; band 6–21 / 23,456 | Set extended family selected to No | Distribution and bands retained; controls disabled | Values retained | CatInput row 4: columns 246, 250, 252 contain No, Yes, `6, 21, 23456` | Same values and cells; PySide controls disabled without clearing | Equivalent |
| GLA | `include_orb` | ORB detail fields | -1.25, -2.5; flex multiple 3.75 | Change ORB to No | ORB detail remains stored; ORB section hidden | Values retained | No ORB details are mapped into CatInput; none of the distinctive numbers appears in generated CTR cells | Same retained values; hidden PySide section; no matching exported numeric cell | Equivalent; no mapping |
| LSDB | `include_orb` | ORB detail fields | -4.25, -5.5; flex multiple 3.75 | Change ORB to No | ORB detail remains stored; ORB section hidden | Values retained | No ORB details are mapped into CatInput; distinctive numbers absent | Same state and unmapped export | Equivalent; no mapping |
| CI | `include_orb` | ORB detail fields | -7.25, -8.5; flex multiple 3.75 | Change ORB to No | ORB detail remains stored; ORB section hidden | Values retained | No ORB details are mapped into CatInput; distinctive numbers absent | Same state and unmapped export | Equivalent; no mapping |
| Terminal Illness Cover | GLA allocation | Product allocation | Dependent selected; GLA absent | Add GLA, then remove GLA | Product allocation stays selected; removal makes dependency invalid | N/A — dependency probe does not persist | C# rejects CTR export before writing while GLA is absent; export succeeds with GLA | Python exporter writes dependent product as Yes both with and without GLA | Approved safety difference: C# blocks invalid export |
| Accidental Death | GLA allocation | Product allocation | Dependent selected; GLA absent | Add GLA, then remove GLA | Product allocation stays selected; removal makes dependency invalid | N/A — dependency probe does not persist | C# rejects CTR export without GLA; export succeeds with GLA | Python exporter writes dependent product as Yes both with and without GLA | Approved safety difference: C# blocks invalid export |
| Accidental Disability | GLA allocation | Product allocation | Dependent selected; GLA absent | Add GLA, then remove GLA | Product allocation stays selected; removal makes dependency invalid | N/A — dependency probe does not persist | C# rejects CTR export without GLA; export succeeds with GLA | Python exporter writes dependent product as Yes both with and without GLA | Approved safety difference: C# blocks invalid export |
| Dismemberment | GLA allocation | Product allocation | Dependent selected; GLA absent | Add GLA, then remove GLA | Product allocation stays selected; removal makes dependency invalid | N/A — dependency probe does not persist | C# rejects CTR export without GLA; export succeeds with GLA | Python exporter writes dependent product as Yes both with and without GLA | Approved safety difference: C# blocks invalid export |
| LSDB Accelerator | GLA allocation | Accelerator variant | Accelerator selected; GLA absent | Add GLA, then remove GLA | Variant remains selected; removal makes dependency invalid | N/A — dependency probe does not persist | C# rejects CTR export without GLA; export succeeds with GLA | Python exporter writes Accelerator as Yes both with and without GLA | Approved safety difference: C# blocks invalid export |
| CI Accelerator | GLA allocation | Accelerator variant | Accelerator selected; GLA absent | Add GLA, then remove GLA | Variant remains selected; removal makes dependency invalid | N/A — dependency probe does not persist | C# rejects CTR export without GLA; export succeeds with GLA | Python exporter writes Accelerator as Yes both with and without GLA | Approved safety difference: C# blocks invalid export |

### FINAL-3 findings and numeric-sign decisions

- **Conditional stale values:** no C# clearing/export discrepancy was found in the
  exercised conditional fields. State retention is intentional where the Python
  reference retains and exports the value; inactive `benefit_multiple` is the
  exception and correctly writes a blank CTR cell.
- **Persistence:** no defect found. Distinctive flat and detail values survive C#
  and Python save/reopen round trips. Python widget tests confirm disabled/hidden
  dependent controls do not clear their values.
- **CTR:** ORB detail values have no CatInput mapping in either implementation.
  Their absence in CTR is therefore recorded as an existing mapping gap, not as a
  newly introduced parity defect. The CTR tests assert both the mapped cells and
  absence of distinctive unmapped ORB values.
- **GLA dependencies:** all six edges are tested in both directions. The C# export
  path now blocks invalid dependent-product configurations before generating a
  CTR. Python currently emits the dependent `Yes` value without GLA. This is an
  intentional C# safety difference: producing an invalid CTR is not preserved as
  parity behavior.
- **Signed ORB paths:** `max_level_change` and `max_voluntary_flex` accept and
  preserve negative values for GLA, LSDB and CI (six product-field cases). The
  same realistic negative values survive state persistence. They are not exported
  because the ORB details are unmapped. No global negative restriction was added.
- **FLEX category multiple remains unresolved:** PySide's table delegate applies
  `QDoubleValidator(0, 1e9, 4)` to the flex-category multiple, rejecting negative
  values. The corresponding Tech Tool workbook evidence has no matching numeric
  validation and C# has no corresponding bound. This remains a business decision;
  no guessed C# bound was introduced.
- **Repository-wide negative restriction reconciliation:** age controls' lower
  bound of zero and the non-negative premium-refund percentage are domain
  constraints; premium-refund clamping is limited to 0–100 percent. `Math.Abs`
  uses in formula/formatting paths are not input sanitizers. ORB's two free-numeric
  fields intentionally have no non-negative validator. The FLEX delegate's
  non-negative bound is field-specific. No unsigned type, generic negative
  clamping, or shared rule prohibiting negatives across unrelated product fields
  was found.

### FINAL-3 verification

| Gate | Result |
|---|---|
| Focused conditional, dependency and CTR tests | 29 passed, 0 failed |
| Python FINAL-3 reference tests | 4 passed, 0 skipped, 0 failed |
| Changed-code standards (`python .migration\tools\code_standards.py --baseline --changed-since 09c0cf8`) | PASS; 8 files, 0 errors, 0 warnings |
| Browser checks | Family Cover: spouse/child fields disabled after choosing Member; Extended Family: unselected extended-family bands disabled; GIP: waiver/HCC fields disabled under N/A/No; GLA: ORB section appears when ORB is selected; GLA-dependent Terminal Illness becomes available after GLA allocation |

| Full build (`dotnet build dotnet\TenderTool.sln`) | Passed; 0 warnings, 0 errors |
| Full .NET suite (`dotnet test dotnet\TenderTool.sln`) | 1,066 passed, 0 skipped, 0 failed |
| Full Python suite (`python -m tests.run_tests`) | 191 passed, 0 skipped, 0 failed |

### FINAL-3 completion counts

| Measure | Result |
|---|---:|
| Conditional product/rule paths exercised | 20 grouped paths, including 9 locked-multiple product paths |
| GLA prerequisite edges exercised in both directions | 6 |
| Conditional stale-value defects found / fixed | 0 / 0 |
| Persistence defects found / fixed | 0 / 0 |
| CTR defects found / fixed | 1 / 1 (block export for invalid GLA-dependent allocations) |
| Dependency defects found / fixed | 1 / 1 (same C# export guard) |
| Signed ORB rule paths resolved | 2 field paths across 3 products (6 product-field cases) |
| Unresolved business decisions | 1 (FLEX category multiple sign/range conflict) |
| Tests added | 9 C# cases, including six data-driven dependency edges; 4 Python tests; 2 existing editor tests extended |

This closes FINAL-3 verification. No Python production behavior or `.migration`
state was changed. Stop here before final user-acceptance polish.

## FINAL-4: owner decisions and persistence evidence

This section supersedes the earlier open FLEX decision.

| Area | Decision and observed behavior | Evidence |
|---|---|---|
| FLEX multiple | Negative values are invalid when ORB and the FLEX structure are active; zero is valid. Invalid values are retained for recovery and reported, not silently cleared. Other signed ORB numeric fields remain signed. ORB detail has no CTR mapping. | `ui/delegates.py` uses `QDoubleValidator(0, 1e9, 4)`; `OrbDetailEditorTests.FlexMultipleUsesOwnerApprovedNonNegativeRule` covers -1, -0.01, 0, 1.25 and 1e9. The browser displayed the error and `aria-invalid` after recovery. |
| GIP/TIP waivers | PySide enables percentage inputs only for yes-like waiver selections; GIP HCC is enabled by yes-like Include HCC, while TIP hides HCC. Inactive values are retained, validated and exported. | `GipTipDetailEditorTests` and FINAL-3 rich conditional round trips. |
| GLA CTC | The definition control and choice validation depend on conversion, not the CTC flag. Disabling conversion retains the value; the established CTR mapping exports it. | `GlaTests` conversion/CTC combinations and FINAL-3 flat conditional round trips. |
| ORB age bands | Inactive ORB is hidden; retained age bands do not block validation. Re-enabling restores and validates them. ORB detail is not mapped to CTR. | `OrbDetailEditorTests.InactiveOrbAgeBandsSurviveRecoveryAndDoNotBlockValidation`; isolated browser recovery and off/on check retained 30 and 20. |

PySide's generic FLEX input delegate also has a 1e9 limit and four decimal
places. The C# change does not enforce those UI limits: the master-data evidence
does not establish them as business limits. Their exact input-parity treatment
remains a technical follow-up; this is separate from the resolved negative-value
decision.

### Persistence matrix (partial)

`Mapped` means source mapping was inspected, not that every property has been
independently proven through the UI. Categories are shared across quotes.

| Editable state | Persisted / restored | Rebound / tested | Remaining evidence |
|---|---|---|---|
| Quote names, order, active quote; shared categories | Mapped | Two-quote round trip; category rename recovered in browser | Complete copy/port inclusion and exclusion matrix |
| Scheme details, commission, fees and rating | Mapped in both directions | Two distinct scheme names round trip; browser scheme-name recovery | Every other property, null/blank boundaries and UI rebind |
| Product allocation, variants and flat benefit fields | Mapped | Registered accessible flat fields round trip across two quotes; browser allocation and GLA multiple recovery | Comprehensive per-field UI rebind and copy/port coverage |
| ORB, FLEX and age bands | Mapped | Rich-detail comparison, null/zero port case, inactive recovery and browser rebind | Full copy/port and all conditional combinations |
| GIP/TIP and Extended Family rich details | Mapped | Representative nested rich-detail round trip; FINAL-3 conditional/CTR tests | Exhaustive editable-property and copy/port coverage |
| Family Cover and other product detail | Flat fields mapped; rich paths require further inventory | Registered flat fields round trip | Verify every applicable rich/editable property |
| Member sheets, row values, category assignments and lineage | Mapped; calculated fields intentionally treated separately | Browser member-name recovery; member ID round trip; existing lineage recovery tests | Every editable member field, import-derived state and copy/port behavior |
| Summary and provenance | Mapped where supported | Existing autosave recovery tests | Full editable-state and provenance inventory |

The two-quote fixture compares every registered accessible flat field and
representative ORB, GIP/TIP and Extended Family details. It is not a complete
maximal-state proof. The null/blank/zero/false port fixture checks selected GLA
and ORB values, not every ported property. No persistence mapping omission was
confirmed in this bounded pass.

In an isolated browser workspace, a Scheme name, category name, product
allocation, flat GLA field, rich ORB field and member-cell edit each appeared
in the next autosave snapshot without an unrelated edit. After a circuit
disconnect, recovering a copy rebound all six values in their controls.
This does not prove every editor or process-shutdown timing.

The PySide ORB save path compacts blank age-band rows, as does the current
Blazor editor. Validation can report an internal blank before compaction; this
is not evidence that blank row positions survive reopen. Unparseable numeric
editor text is saved as blank with an explicit warning; lossless recovery of
invalid in-progress text is not established.

FINAL-4 verification so far: focused tests 62 passed; solution build passed
without warnings; full .NET suite 1,078 passed; Python suite 191 passed;
changed-code standards passed with two advisory warnings. Full property-by-
property persistence inventory, exhaustive copy/port proof and all UI rebind
paths remain open; do not treat FINAL-4 persistence completeness as verified.
