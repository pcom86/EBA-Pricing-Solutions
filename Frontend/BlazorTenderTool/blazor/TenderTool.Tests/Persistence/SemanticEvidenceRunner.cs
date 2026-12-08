#nullable enable

namespace TenderTool.Tests.Persistence;

internal static class SemanticEvidenceRunner
{
    public static async Task<SemanticRunnerResult> RunAsync(ProductMatrixEvidence matrix)
    {
        var passed = new HashSet<string>(StringComparer.Ordinal);
        Run(passed, "root", new PersistenceRootInventoryTests().RootPropertiesRequireAnExplicitPersistenceDisposition);
        Run(passed, "root-computed", RootComputed);
        Run(passed, "category-computed", new Core.CategoriesTests().CategorySetQueriesAndEditsPreserveOrderAndReuseFreeCodes);
        Run(passed, "nested", new NestedPropertyPersistenceTests().EveryNestedScalarHasAnObservableDocumentRoundTrip);
        Run(passed, "benefit-guard", new BenefitImplementationGuardTests().NewBenefitImplementationsRequireAReviewedSemanticContract);
        Run(passed, "member-schema", new MemberStoreTests().SchemaUsesMemberRowFieldOrderAndParquetTypes);
        Run(passed, "source-boundary", SourceBoundary);
        Run(passed, "compiled-boundary", new LineageBoundaryIlTests().CompiledProductionEventAccessRequiresAnApprovedBoundary);
        Run(passed, "reflection-boundary", ReflectionBoundary);
        Run(passed, "lineage-contract", () => new LineageContractEvidenceTests(matrix).RequiredPayloadEvidenceIsCalculatedFromProductionEvents());
        Run(passed, "placeholder", Placeholder);
        Run(passed, "placeholder-rejection", new BenefitImplementationGuardTests().MemberDataBenefitPersistenceIsExplicitlyRejected);
        await Run(passed, "matrix", async () =>
        {
            await new ProductMatrixRoundTripTests(matrix).EveryRegistryFieldAndShapeSurvivesPersistenceAndTransfer();
            matrix.Verify(FindMatrix());
        });
        await Run(passed, "collections", Collections);
        await Run(passed, "semantic", Semantic);
        await Run(passed, "member-fields", new MemberPropertyPersistenceTests().EveryMemberFieldExceptComputedSurvivesParquetRoundTrip);
        await Run(passed, "references", new MemberReferencesDispositionTests().ConstructorPlaceholderCopiesInMemoryButIsNotSavedOrReconstructed);
        await Run(passed, "book", Book);
        await Run(passed, "census", Census);
        var metadata = await LineageMetadataPersistenceTests.MeasureMetadata();
        Assert.True(passed.Add("lineage-metadata"));
        await Run(passed, "lineage-first", FirstSave);
        await Run(passed, "lineage-life", new LineageApplicationProducerTests().ProductionMemberWorkflowsEmitAndPreserveTheirPayloads);
        await Run(passed, "lineage-census", new LineageApplicationProducerTests().CensusReplacementRetainsCompleteExistingEventSet);
        return new SemanticRunnerResult(passed, metadata);
    }

    private static void Run(HashSet<string> passed, string id, Action check)
    {
        check();
        Assert.True(passed.Add(id), $"Duplicate evidence ID: {id}");
    }

    private static async Task Run(HashSet<string> passed, string id, Func<Task> check)
    {
        await check();
        Assert.True(passed.Add(id), $"Duplicate evidence ID: {id}");
    }

    private static void SourceBoundary()
    {
        var guard = new LineageProducerGuardTests();
        guard.EventFactoryCallSitesRequireAnOperationDisposition();
        guard.DirectEventWritesRequireAReviewedCreationOrPersistenceDisposition();
        guard.EventCollectionAccessRequiresReviewEvenWhenPassedThroughAHelper();
    }

    private static void RootComputed()
    {
        var tests = new Core.AppStateTests();
        tests.InitialStateProxiesSchemeAndRejectsInvalidActiveIndices();
        tests.AddQuoteCopiesActiveSchemeAndHonorsMaximum();
    }

    private static async Task FirstSave()
    {
        var tests = new FirstSaveLineageTests();
        await tests.FirstSaveCreatesFinalSnapshotWithoutChangingExistingLineageOrMembers();
        await tests.FirstSaveCreatesNewIdentityAndFinalWithoutInventingInitialSnapshot();
    }

    private static void ReflectionBoundary()
    {
        var guard = new LineageReflectionBoundaryTests();
        guard.ProductionContainsNoUnreviewedReflectionOrDynamicLineageCreators();
        guard.CompiledProductionHasNoUnreviewedReflectionOrDynamicCalls();
    }

    private static void Placeholder()
    {
        var guard = new PlaceholderReachabilityTests();
        guard.ProductionReferencesToPlaceholderRequireReview("MemberDataBenefit", "MemberDataBenefit.cs", "");
        foreach (var symbol in new[] { "MemberReferences", "memberReferences", "_memberReferences" })
            guard.ProductionReferencesToPlaceholderRequireReview(symbol, "MemberCensus.cs", "");
        guard.PlaceholderReferenceCollectionHasNoPublicMutationApi();
        guard.NonemptyReferenceConstructorCallsRequireReview();
    }

    private static async Task Collections()
    {
        var tests = new PersistenceCollectionClosureTests();
        foreach (var count in new[] { 0, 1, 3 })
        {
            await tests.ProductAndPortfolioCollectionsPreserveEveryCategoryEntry(count);
            await tests.NestedCollectionsAndMemberRowsSurviveContainerAndAutosave(count);
        }
    }

    private static async Task Semantic()
    {
        var tests = new SemanticBranchProjectionTests();
        foreach (var count in new[] { 0, 1, 2 })
            await tests.BenefitMembersAndSummarySurvivePersistenceAndTransfers(count);
        tests.SupportedMemberPropertySamplesAreNonDefault();
    }

    private static async Task Book()
    {
        var tests = new MemberBookReplacementProjectionTests();
        await tests.WholeBookReplacementPreservesOtherStateAndSurvivesPersistence(0, 1);
        await tests.WholeBookReplacementPreservesOtherStateAndSurvivesPersistence(1, 0);
    }

    private static async Task Census()
    {
        var tests = new MasterCensusProjectionTests();
        tests.ImportResultSchemaRequiresReviewWhenItChanges();
        await tests.ImportReplacesOnlyMasterAndSurvivesTransferAndRecovery(true);
        await tests.ImportReplacesOnlyMasterAndSurvivesTransferAndRecovery(false);
        await tests.ConfirmationRefusalEmptyAndMalformedInputLeaveWholeStateAndRecoveryUntouched();
    }

    private static string FindMatrix()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "Tender_Tool_Product_Persistence_Matrix.json");
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException("Tender_Tool_Product_Persistence_Matrix.json was not found.");
    }
}
