#nullable enable

namespace TenderTool.Tests.Persistence;

public sealed class SemanticBranchContractTests
{
    [Fact]
    public void EverySemanticBranchNamesExecutableEvidence()
    {
        var contracts = Contracts();
        Assert.Equal(
            ["AppState/root", "Scheme", "Categories", "Products", "Benefits", "Members", "Lineage", "Summary"],
            contracts.Keys);
        foreach (var (branch, contract) in contracts)
        {
            Assert.False(string.IsNullOrWhiteSpace(contract.Persistence), branch);
            Assert.NotNull(contract.Projection.GetMethod("Project"));
            Assert.NotNull(contract.Fixture.GetMethod("CreateState",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static));
            Assert.Equal(["save/load", "autosave", "copy", "port", "schema"],
                contract.Evidence.Keys);
            foreach (var (kind, (type, name)) in contract.Evidence)
            {
                var method = type.GetMethod(name);
                Assert.True(method is not null && method.IsDefined(typeof(FactAttribute), true),
                    $"{branch} lacks executable {kind} evidence: {type.Name}.{name}");
            }
        }
    }

    private static Dictionary<string, SemanticBranchContract> Contracts() => new()
    {
        ["AppState/root"] = Branch(typeof(WholeTenderToolStateProjection), typeof(PersistenceRootInventoryTests),
            nameof(PersistenceRootInventoryTests.RootPropertiesRequireAnExplicitPersistenceDisposition)),
        ["Scheme"] = Branch(typeof(WholeTenderToolStateProjection), typeof(NestedPropertyPersistenceTests),
            nameof(NestedPropertyPersistenceTests.EveryNestedScalarHasAnObservableDocumentRoundTrip)),
        ["Categories"] = Branch(typeof(WholeTenderToolStateProjection), typeof(PersistenceRootInventoryTests),
            nameof(PersistenceRootInventoryTests.RootPropertiesRequireAnExplicitPersistenceDisposition)),
        ["Products"] = Branch(typeof(ProductStateProjection), typeof(ReachableProductGraphTests),
            nameof(ReachableProductGraphTests.EveryRegisteredProductAndVariantHasADiscoveredCategoryImplementation)),
        ["Benefits"] = Branch(typeof(BenefitStateProjection), typeof(BenefitImplementationGuardTests),
            nameof(BenefitImplementationGuardTests.NewBenefitImplementationsRequireAReviewedSemanticContract)),
        ["Members"] = Branch(typeof(MemberStateProjection), typeof(MemberStoreTests),
            nameof(MemberStoreTests.SchemaUsesMemberRowFieldOrderAndParquetTypes)),
        ["Lineage"] = Branch(typeof(LineageStateProjection), typeof(LineageDispositionTests),
            nameof(LineageDispositionTests.EveryLineageProjectionFieldHasPersistenceAndTransferDisposition)),
        ["Summary"] = Branch(typeof(SummaryStateProjection), typeof(PersistenceRootInventoryTests),
            nameof(PersistenceRootInventoryTests.RootPropertiesRequireAnExplicitPersistenceDisposition))
    };

    private static SemanticBranchContract Branch(Type projection, Type guard, string guardMethod) =>
        new("persisted; generated or transient substate has explicit dispositions", projection,
            typeof(WholeStateProjectionTests), new Dictionary<string, (Type, string)>
            {
                ["save/load"] = (typeof(WholeStateProjectionTests),
                    nameof(WholeStateProjectionTests.MixedTwoQuoteStateSurvivesContainerAndSqlite)),
                ["autosave"] = (typeof(WholeStateProjectionTests),
                    nameof(WholeStateProjectionTests.MixedTwoQuoteStateSurvivesContainerAndSqlite)),
                ["copy"] = (typeof(WholeTransferProjectionTests),
                    nameof(WholeTransferProjectionTests.WholeStateTransferMatchesSourceDispositions)),
                ["port"] = (typeof(WholeTransferProjectionTests),
                    nameof(WholeTransferProjectionTests.WholeStateTransferMatchesSourceDispositions)),
                ["schema"] = (guard, guardMethod)
            }, null);
}
