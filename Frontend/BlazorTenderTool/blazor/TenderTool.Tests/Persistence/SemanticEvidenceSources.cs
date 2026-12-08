#nullable enable

using System.Reflection;

namespace TenderTool.Tests.Persistence;

internal static class SemanticEvidenceSources
{
    public static IReadOnlyDictionary<string, (Type Type, string[] Methods)> All { get; } =
        new Dictionary<string, (Type, string[])>
        {
            ["root"] = (typeof(PersistenceRootInventoryTests), [nameof(PersistenceRootInventoryTests.RootPropertiesRequireAnExplicitPersistenceDisposition)]),
            ["root-computed"] = (typeof(Core.AppStateTests), [nameof(Core.AppStateTests.InitialStateProxiesSchemeAndRejectsInvalidActiveIndices),
                nameof(Core.AppStateTests.AddQuoteCopiesActiveSchemeAndHonorsMaximum)]),
            ["category-computed"] = (typeof(Core.CategoriesTests), [nameof(Core.CategoriesTests.CategorySetQueriesAndEditsPreserveOrderAndReuseFreeCodes)]),
            ["nested"] = (typeof(NestedPropertyPersistenceTests), [nameof(NestedPropertyPersistenceTests.EveryNestedScalarHasAnObservableDocumentRoundTrip)]),
            ["whole"] = (typeof(SemanticBranchDifferenceTests), [nameof(SemanticBranchDifferenceTests.WholeStateDifferencesAreCountedBySemanticBranch)]),
            ["matrix"] = (typeof(ProductMatrixRoundTripTests), [nameof(ProductMatrixRoundTripTests.EveryRegistryFieldAndShapeSurvivesPersistenceAndTransfer)]),
            ["benefit-guard"] = (typeof(BenefitImplementationGuardTests), [nameof(BenefitImplementationGuardTests.NewBenefitImplementationsRequireAReviewedSemanticContract)]),
            ["placeholder-rejection"] = (typeof(BenefitImplementationGuardTests), [nameof(BenefitImplementationGuardTests.MemberDataBenefitPersistenceIsExplicitlyRejected)]),
            ["placeholder"] = (typeof(PlaceholderReachabilityTests), [nameof(PlaceholderReachabilityTests.ProductionReferencesToPlaceholderRequireReview),
                nameof(PlaceholderReachabilityTests.PlaceholderReferenceCollectionHasNoPublicMutationApi), nameof(PlaceholderReachabilityTests.NonemptyReferenceConstructorCallsRequireReview)]),
            ["collections"] = (typeof(PersistenceCollectionClosureTests), [nameof(PersistenceCollectionClosureTests.ProductAndPortfolioCollectionsPreserveEveryCategoryEntry),
                nameof(PersistenceCollectionClosureTests.NestedCollectionsAndMemberRowsSurviveContainerAndAutosave)]),
            ["semantic"] = (typeof(SemanticBranchProjectionTests), [nameof(SemanticBranchProjectionTests.BenefitMembersAndSummarySurvivePersistenceAndTransfers),
                nameof(SemanticBranchProjectionTests.SupportedMemberPropertySamplesAreNonDefault)]),
            ["member-schema"] = (typeof(MemberStoreTests), [nameof(MemberStoreTests.SchemaUsesMemberRowFieldOrderAndParquetTypes)]),
            ["member-fields"] = (typeof(MemberPropertyPersistenceTests), [nameof(MemberPropertyPersistenceTests.EveryMemberFieldExceptComputedSurvivesParquetRoundTrip)]),
            ["references"] = (typeof(MemberReferencesDispositionTests), [nameof(MemberReferencesDispositionTests.ConstructorPlaceholderCopiesInMemoryButIsNotSavedOrReconstructed)]),
            ["book"] = (typeof(MemberBookReplacementProjectionTests), [nameof(MemberBookReplacementProjectionTests.WholeBookReplacementPreservesOtherStateAndSurvivesPersistence)]),
            ["census"] = (typeof(MasterCensusProjectionTests), [nameof(MasterCensusProjectionTests.ImportResultSchemaRequiresReviewWhenItChanges),
                nameof(MasterCensusProjectionTests.ImportReplacesOnlyMasterAndSurvivesTransferAndRecovery), nameof(MasterCensusProjectionTests.ConfirmationRefusalEmptyAndMalformedInputLeaveWholeStateAndRecoveryUntouched)]),
            ["source-boundary"] = (typeof(LineageProducerGuardTests), [nameof(LineageProducerGuardTests.EventFactoryCallSitesRequireAnOperationDisposition),
                nameof(LineageProducerGuardTests.DirectEventWritesRequireAReviewedCreationOrPersistenceDisposition), nameof(LineageProducerGuardTests.EventCollectionAccessRequiresReviewEvenWhenPassedThroughAHelper)]),
            ["compiled-boundary"] = (typeof(LineageBoundaryIlTests), [nameof(LineageBoundaryIlTests.CompiledProductionEventAccessRequiresAnApprovedBoundary)]),
            ["reflection-boundary"] = (typeof(LineageReflectionBoundaryTests), [nameof(LineageReflectionBoundaryTests.ProductionContainsNoUnreviewedReflectionOrDynamicLineageCreators),
                nameof(LineageReflectionBoundaryTests.CompiledProductionHasNoUnreviewedReflectionOrDynamicCalls)]),
            ["lineage-contract"] = (typeof(LineageContractEvidenceTests), [nameof(LineageContractEvidenceTests.RequiredPayloadEvidenceIsCalculatedFromProductionEvents)]),
            ["lineage-metadata"] = (typeof(LineageMetadataPersistenceTests), [nameof(LineageMetadataPersistenceTests.OpenMetadataSurvivesPersistenceAndSourcePreservationOnTransfer)]),
            ["lineage-first"] = (typeof(FirstSaveLineageTests), [nameof(FirstSaveLineageTests.FirstSaveCreatesFinalSnapshotWithoutChangingExistingLineageOrMembers),
                nameof(FirstSaveLineageTests.FirstSaveCreatesNewIdentityAndFinalWithoutInventingInitialSnapshot)]),
            ["lineage-life"] = (typeof(LineageApplicationProducerTests), [nameof(LineageApplicationProducerTests.ProductionMemberWorkflowsEmitAndPreserveTheirPayloads)]),
            ["lineage-census"] = (typeof(LineageApplicationProducerTests), [nameof(LineageApplicationProducerTests.CensusReplacementRetainsCompleteExistingEventSet)])
        };

    public static IReadOnlyDictionary<string, string[]> Validate()
    {
        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (id, (type, methods)) in All)
        {
            foreach (var name in methods)
            {
                var method = type.GetMethod(name) ?? throw new InvalidOperationException($"{id}: missing test {type.Name}.{name}");
                var fact = method.GetCustomAttribute<FactAttribute>()
                    ?? throw new InvalidOperationException($"{id}: {type.Name}.{name} is not a test.");
                if (!string.IsNullOrEmpty(fact.Skip))
                    throw new InvalidOperationException($"{id}: {type.Name}.{name} is skipped: {fact.Skip}");
            }
            result[id] = methods.Select(name => $"{type.Name}.{name}").ToArray();
        }
        return result;
    }
}
