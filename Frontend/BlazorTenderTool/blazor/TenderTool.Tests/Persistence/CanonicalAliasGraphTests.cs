#nullable enable

using TenderTool.StateGraph;

namespace TenderTool.Tests.Persistence;

public sealed class CanonicalAliasGraphTests
{
    [Fact]
    public void QuoteAndActiveSchemeAliasesPreserveTheirCanonicalMember()
    {
        var graph = CanonicalAliasGraph.Create(ReachableStateGraph.DiscoverPersistenceRoot());
        var name = Assert.Single(graph, node => node.Path == "AppState.Quotes[].Name");
        Assert.Contains("AppState.ActiveQuote.Name", name.SourcePaths);
        Assert.Contains("AppState.Quotes[].Name", name.SourcePaths);
        Assert.Contains("AppState._quotes[].Name", name.SourcePaths);
        Assert.Contains("AppState._quotesView[].Name", name.SourcePaths);
        var scheme = Assert.Single(graph, node => node.Path == "AppState.Quotes[].Scheme.Details.SchemeName");
        Assert.Contains("AppState.Scheme.Details.SchemeName", scheme.SourcePaths);
        Assert.Contains("AppState.Quotes[].Scheme.Details.SchemeName", scheme.SourcePaths);
    }

    [Fact]
    public void DistinctProductKeysAreNotCollapsed()
    {
        var gla = "AppState.ActiveQuote.Products[\"GLA\"].Categories[\"1000\"].BenefitMultiple";
        var gip = "AppState.ActiveQuote.Products[\"GIP\"].Categories[\"1000\"].BenefitMultiple";
        Assert.NotEqual(CanonicalAliasGraph.CanonicalPath(gla), CanonicalAliasGraph.CanonicalPath(gip));
        Assert.Equal("AppState.Quotes[].Products[\"GLA\"].Categories[\"1000\"].BenefitMultiple",
            CanonicalAliasGraph.CanonicalPath(gla));
    }

    [Fact]
    public void ConflictingAliasMetadataFailsWithCanonicalPath()
    {
        StateGraphNode[] nodes =
        [
            new("AppState.ActiveQuote.Name", "Quote", "Name", "string", "scalar"),
            new("AppState.Quotes[].Name", "OtherQuote", "Name", "string", "scalar")
        ];
        var error = Assert.Throws<InvalidOperationException>(() => CanonicalAliasGraph.Create(nodes));
        Assert.Contains("AppState.Quotes[].Name", error.Message);
    }
}
