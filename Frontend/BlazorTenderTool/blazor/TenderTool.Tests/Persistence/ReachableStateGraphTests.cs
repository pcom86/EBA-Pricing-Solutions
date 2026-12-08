#nullable enable

using TenderTool.StateGraph;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class ReachableStateGraphTests
{
    [Fact]
    public async Task DiscoveryMatchesManifest()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var actual = StateGraphManifest.Render(ReachableStateGraph.DiscoverPersistenceRoot(),
            provider.GetRequiredService<ProductRegistry>());
        var expected = File.ReadAllText(ManifestPath()).Replace("\r\n", "\n", StringComparison.Ordinal);
        var expectedLines = expected.Split('\n').ToHashSet(StringComparer.Ordinal);
        var actualLines = actual.Split('\n').ToHashSet(StringComparer.Ordinal);
        var changes = actualLines.Except(expectedLines, StringComparer.Ordinal).Take(20)
            .Concat(expectedLines.Except(actualLines, StringComparer.Ordinal).Take(20));
        Assert.True(actual == expected,
            "Reachable graph changed; investigate the listed paths before regenerating. Disposition proof remains open:\n"
            + string.Join("\n", changes));
    }

    [Fact]
    public void DiscoveryIncludesMethodExposedCollectionsAndPolymorphicState()
    {
        var paths = ReachableStateGraph.DiscoverPersistenceRoot().Select(node => node.Path).ToArray();
        Assert.Contains("AppState.Quotes[].Members._memberSheets[value][].Dob", paths);
        Assert.Contains(paths, path => path.StartsWith(
            "AppState.Quotes[].Benefits._benefitDetails[value][value]<", StringComparison.Ordinal));
        Assert.Contains("AppState.Quotes[].CategoryState._allocations{key}", paths);
        Assert.Contains("AppState.Quotes[].Members.Lineage.Changes", paths);
        Assert.Contains("AppState.Quotes[].ProductBenefits[value][value]<GlaCategory>.BenefitMultiple", paths);
        Assert.Equal(paths.Length, paths.Distinct(StringComparer.Ordinal).Count());
    }

    private static string ManifestPath()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "Tender_Tool_Reachable_State_Manifest.md");
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException("Reachable state manifest was not found.");
    }
}
