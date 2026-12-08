# Tender Tool persistence completeness audit

Regenerate after building: `pwsh -File dotnet\TenderTool.Tests\Persistence\GeneratePersistenceAudit.ps1`. The generator executes the closure test and writes only on success.

## Product matrix

- Products: 15; variants: 6; keys: 516/516.
- Missing: 0; duplicate: 0; invalid: 0.
- Save/load: 0; autosave: 0; copy: 0; port: 0.
- The matrix comprises independently exercised fixtures; the complete suite provides coverage.

## Lineage

- Approved APIs: `AppendChangeEvent`, `AppendStructuralEvent`, `AppendSuggestionDecisionEvent`.
- Source, compiled-call, and reflection/dynamic boundary checks are executed by the closure test; no unclassified sites were found.
- Operations: 9/9; fields: 19/19; required operation/key pairs: 39/39.
- Metadata mode: open extension metadata, persisted losslessly. Copy and port create new branches without source event history.
- Metadata save/load differences: 0; metadata autosave differences: 0.
- Unclassified contract entries: 0.
- Save/load: 0; autosave: 0; copy: 0; port: 0.

## Dispositions

| Branch | Semantic path | Disposition | Reason | Evidence ID |
|---|---|---|---|---|
| AppState/root | `AppState.ActiveQuote` | Computed | Alias of the active quote. | `root-computed` |
| AppState/root | `AppState.Scheme` | Computed | Alias of the active quote Scheme. | `root-computed` |
| AppState/root | `AppState.CanAddQuote` | Computed | Derived from the quote count. | `root-computed` |
| AppState/root | `AppState.CopyOrPort` | TransferNotApplicable | Copy and port add a quote; they do not clone the AppState root. | `whole` |
| Categories | `Categories.Count` | Computed | Derived from the category collection. | `category-computed` |
| Categories | `Categories.Codes` | Computed | Derived from the ordered category collection. | `category-computed` |
| Benefits | `Benefits.MemberDataBenefit` | UnreachableCompatibility | No production consumer constructs this compatibility type; persistence rejects it. | `placeholder` |
| Members | `Members.MemberReferences` | UnreachableCompatibility | Constructor-only placeholder has no production writer or meaningful Python counterpart. | `references` |
| Members | `Members.Sheets[].Rows[].Computed` | Computed | Pricing scratch values are omitted from persistence and retained by in-memory transfer. | `semantic` |
| Lineage | `Lineage.FinalSnapshot.captured_at` | GeneratedPersistenceMetadata | Saving or recovery recaptures the final snapshot timestamp. | `lineage-first` |
| Lineage | `Lineage.QuoteDatasetId.Copy` | RegeneratedOnCopy | Ordinary copy starts a new lineage branch. | `lineage-life` |
| Lineage | `Lineage.QuoteDatasetId.Port` | RegeneratedOnPort | Member-source port starts a new lineage branch. | `lineage-life` |
| Lineage | `Lineage.Changes.Copy` | RegeneratedOnCopy | A new copy branch starts without its source event history. | `lineage-life` |
| Lineage | `Lineage.Changes.Port` | RegeneratedOnPort | A new port branch starts without its source event history. | `lineage-life` |
| Lineage | `Lineage.CreatedAt.Copy` | RegeneratedOnCopy | The new branch derives its own value rather than copying the source value. | `lineage-life` |
| Lineage | `Lineage.CreatedAt.Port` | RegeneratedOnPort | The new branch derives its own value rather than copying the source value. | `lineage-life` |
| Lineage | `Lineage.InitialSnapshot.Copy` | RegeneratedOnCopy | The new branch starts without the source snapshot. | `lineage-life` |
| Lineage | `Lineage.InitialSnapshot.Port` | RegeneratedOnPort | The new branch starts without the source snapshot. | `lineage-life` |
| Lineage | `Lineage.FinalSnapshot.Copy` | RegeneratedOnCopy | The new branch starts without the source snapshot. | `lineage-life` |
| Lineage | `Lineage.FinalSnapshot.Port` | RegeneratedOnPort | The new branch starts without the source snapshot. | `lineage-life` |
| Lineage | `Lineage.SchemaVersion.Copy` | RegeneratedOnCopy | The new branch derives its own value rather than copying the source value. | `lineage-life` |
| Lineage | `Lineage.SchemaVersion.Port` | RegeneratedOnPort | The new branch derives its own value rather than copying the source value. | `lineage-life` |
| Lineage | `Lineage.DerivedFromDatasetId.Copy` | RegeneratedOnCopy | The new branch derives its own value rather than copying the source value. | `lineage-life` |
| Lineage | `Lineage.DerivedFromDatasetId.Port` | RegeneratedOnPort | The new branch derives its own value rather than copying the source value. | `lineage-life` |
| Lineage | `Lineage.LineageStatus.Copy` | RegeneratedOnCopy | The new branch derives its own value rather than copying the source value. | `lineage-life` |
| Lineage | `Lineage.LineageStatus.Port` | RegeneratedOnPort | The new branch derives its own value rather than copying the source value. | `lineage-life` |
| Lineage | `Lineage.SourceDatasetId.Generated` | GeneratedPersistenceMetadata | The first save creates this value when lineage is absent. | `lineage-first` |
| Lineage | `Lineage.QuoteDatasetId.Generated` | GeneratedPersistenceMetadata | The first save creates this value when lineage is absent. | `lineage-first` |
| Lineage | `Lineage.CreatedAt.Generated` | GeneratedPersistenceMetadata | The first save creates this value when lineage is absent. | `lineage-first` |

## Eight branches

| Branch | Schema | Save/load | Autosave | Copy | Port | Unexplained |
|---|---|---:|---:|---:|---:|---:|
| AppState/root | PASS | 0 | 0 | 0 | 0 | 0 |
| Scheme | PASS | 0 | 0 | 0 | 0 | 0 |
| Categories | PASS | 0 | 0 | 0 | 0 | 0 |
| Products | PASS | 0 | 0 | 0 | 0 | 0 |
| Benefits | PASS | 0 | 0 | 0 | 0 | 0 |
| Members | PASS | 0 | 0 | 0 | 0 | 0 |
| Lineage | PASS | 0 | 0 | 0 | 0 | 0 |
| Summary | PASS | 0 | 0 | 0 | 0 | 0 |

## Aggregate

- Save/load: 0; autosave: 0; copy: 0; port: 0; lineage unexplained: 0.

## Executable evidence

- **AppState/root:** root.schema, root.quote-collection-order-active-metadata, root.multiquote-save-recovery.
- **Scheme:** scheme.reflected-scalars-nested-mapping, scheme.save-recovery-copy-nine-ports.
- **Categories:** categories.schema-order-code-name, categories.zero-one-multiple-allocations, categories.copy-nine-ports.
- **Products:** products.registry-matrix-schema, products.matrix-save-recovery-copy-port.
- **Benefits:** benefits.implementations, benefits.premium-refund-rich-fields, benefits.collections-save-recovery-copy-port, benefits.placeholder-disposition.
- **Members:** members.persisted-row-schema, members.sheets-rows-assignments, members.book-replacement, members.census-confirmed-empty-refused-malformed, members.save-recovery-copy-port, members.references-disposition.
- **Lineage:** lineage.fields-operations-required-keys, lineage.approved-source-calls, lineage.compiled-calls, lineage.reflection-dynamic-search, lineage.metadata-open-lossless, lineage.first-save-resave-hashes, lineage.save-recovery-copy-nine-ports, lineage.book-and-census.
- **Summary:** summary.root-schema, summary.nested-save-recovery-copy-port.

- `root`: PersistenceRootInventoryTests.RootPropertiesRequireAnExplicitPersistenceDisposition.
- `root-computed`: AppStateTests.InitialStateProxiesSchemeAndRejectsInvalidActiveIndices; AppStateTests.AddQuoteCopiesActiveSchemeAndHonorsMaximum.
- `category-computed`: CategoriesTests.CategorySetQueriesAndEditsPreserveOrderAndReuseFreeCodes.
- `nested`: NestedPropertyPersistenceTests.EveryNestedScalarHasAnObservableDocumentRoundTrip.
- `whole`: SemanticBranchDifferenceTests.WholeStateDifferencesAreCountedBySemanticBranch.
- `matrix`: ProductMatrixRoundTripTests.EveryRegistryFieldAndShapeSurvivesPersistenceAndTransfer.
- `benefit-guard`: BenefitImplementationGuardTests.NewBenefitImplementationsRequireAReviewedSemanticContract.
- `placeholder-rejection`: BenefitImplementationGuardTests.MemberDataBenefitPersistenceIsExplicitlyRejected.
- `placeholder`: PlaceholderReachabilityTests.ProductionReferencesToPlaceholderRequireReview; PlaceholderReachabilityTests.PlaceholderReferenceCollectionHasNoPublicMutationApi; PlaceholderReachabilityTests.NonemptyReferenceConstructorCallsRequireReview.
- `collections`: PersistenceCollectionClosureTests.ProductAndPortfolioCollectionsPreserveEveryCategoryEntry; PersistenceCollectionClosureTests.NestedCollectionsAndMemberRowsSurviveContainerAndAutosave.
- `semantic`: SemanticBranchProjectionTests.BenefitMembersAndSummarySurvivePersistenceAndTransfers; SemanticBranchProjectionTests.SupportedMemberPropertySamplesAreNonDefault.
- `member-schema`: MemberStoreTests.SchemaUsesMemberRowFieldOrderAndParquetTypes.
- `member-fields`: MemberPropertyPersistenceTests.EveryMemberFieldExceptComputedSurvivesParquetRoundTrip.
- `references`: MemberReferencesDispositionTests.ConstructorPlaceholderCopiesInMemoryButIsNotSavedOrReconstructed.
- `book`: MemberBookReplacementProjectionTests.WholeBookReplacementPreservesOtherStateAndSurvivesPersistence.
- `census`: MasterCensusProjectionTests.ImportResultSchemaRequiresReviewWhenItChanges; MasterCensusProjectionTests.ImportReplacesOnlyMasterAndSurvivesTransferAndRecovery; MasterCensusProjectionTests.ConfirmationRefusalEmptyAndMalformedInputLeaveWholeStateAndRecoveryUntouched.
- `source-boundary`: LineageProducerGuardTests.EventFactoryCallSitesRequireAnOperationDisposition; LineageProducerGuardTests.DirectEventWritesRequireAReviewedCreationOrPersistenceDisposition; LineageProducerGuardTests.EventCollectionAccessRequiresReviewEvenWhenPassedThroughAHelper.
- `compiled-boundary`: LineageBoundaryIlTests.CompiledProductionEventAccessRequiresAnApprovedBoundary.
- `reflection-boundary`: LineageReflectionBoundaryTests.ProductionContainsNoUnreviewedReflectionOrDynamicLineageCreators; LineageReflectionBoundaryTests.CompiledProductionHasNoUnreviewedReflectionOrDynamicCalls.
- `lineage-contract`: LineageContractEvidenceTests.RequiredPayloadEvidenceIsCalculatedFromProductionEvents.
- `lineage-metadata`: LineageMetadataPersistenceTests.OpenMetadataSurvivesPersistenceAndSourcePreservationOnTransfer.
- `lineage-first`: FirstSaveLineageTests.FirstSaveCreatesFinalSnapshotWithoutChangingExistingLineageOrMembers; FirstSaveLineageTests.FirstSaveCreatesNewIdentityAndFinalWithoutInventingInitialSnapshot.
- `lineage-life`: LineageApplicationProducerTests.ProductionMemberWorkflowsEmitAndPreserveTheirPayloads.
- `lineage-census`: LineageApplicationProducerTests.CensusReplacementRetainsCompleteExistingEventSet.
