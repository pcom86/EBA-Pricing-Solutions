#nullable enable

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;
using Xunit.Abstractions;

namespace TenderTool.Tests.Persistence;

public sealed class SemanticBranchDifferenceTests(ITestOutputHelper output)
{
    [Fact]
    public void CountsDifferencesAndRejectsUnclassifiedPaths()
    {
        var counts = new SemanticProjectionDifferenceCounter();
        counts.Compare(0, new Dictionary<string, string> { ["AppState.Summary[\"amount\"]"] = "1" },
            new Dictionary<string, string> { ["AppState.Summary[\"amount\"]"] = "2" });
        Assert.Equal(1, counts.Results().Single(item => item.Branch == "Summary").SaveLoadDifferences);
        Assert.Throws<InvalidOperationException>(() => counts.Compare(0,
            new Dictionary<string, string> { ["AppState.Unknown"] = "1" },
            new Dictionary<string, string> { ["AppState.Unknown"] = "1" }));
    }

    [Fact]
    public void GateRejectsNonzeroDifferencesAndUndocumentedExclusions()
    {
        var results = new SemanticProjectionDifferenceCounter().Results().Select(item => item with
        {
            SchemaGuard = true, UnexplainedSemanticPaths = 0, ExcludedPaths = [], Dispositions = []
        }).ToArray();
        results[0] = results[0] with { CopyDifferences = 1, ExcludedPaths = ["AppState.Synthetic"] };
        var error = Assert.Throws<InvalidOperationException>(() => SemanticBranchEvidenceGate.Validate(results));
        Assert.Contains("AppState/root: copy differences 1.", error.Message);
        Assert.Contains("AppState/root: exclusion AppState.Synthetic lacks an evidenced disposition.", error.Message);
    }

    [Fact]
    public async Task WholeStateDifferencesAreCountedBySemanticBranch()
    {
        var results = await MeasureWholeStateDifferences();
        foreach (var result in results)
        {
            output.WriteLine("SEMANTIC_DIFFERENCE " + JsonSerializer.Serialize(result));
            Assert.Equal(0, result.SaveLoadDifferences);
            Assert.Equal(0, result.AutosaveDifferences);
            Assert.Equal(0, result.CopyDifferences);
            Assert.Equal(0, result.PortDifferences);
        }
        var blocked = Assert.Throws<InvalidOperationException>(() => SemanticBranchEvidenceGate.Validate(results));
        Assert.Contains("AppState/root: schema guard is not proven.", blocked.Message);
        Assert.Contains("Lineage: unexplained semantic paths are not proven zero.", blocked.Message);
    }

    internal static async Task<IReadOnlyList<SemanticBranchEvidence>> MeasureWholeStateDifferences()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var counts = new SemanticProjectionDifferenceCounter();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var persistence = new StatePersistence(registry);
        var repository = new SqliteAutosaveRepository(database, persistence, database.Options, database.Clock);
        foreach (var blank in new[] { false, true })
        {
            var state = WholeStateProjectionTests.CreateState(registry, blank);
            await ComparePersistence(state, registry, persistence, repository, counts);
            CompareTransfers(state, registry, counts);
        }
        return counts.Results();
    }

    private static async Task ComparePersistence(AppState state, ProductRegistry registry,
        StatePersistence persistence, SqliteAutosaveRepository repository, SemanticProjectionDifferenceCounter counts)
    {
        var bytes = await persistence.SaveStateBytesAsync(state);
        var expected = WholeTenderToolStateProjection.Project(state, registry);
        var loaded = await persistence.LoadStateBytesAsync(bytes);
        counts.Compare(0, expected, WholeTenderToolStateProjection.Project(loaded, registry));
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState(registry);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        counts.Compare(1, expected, WholeTenderToolStateProjection.Project(recovered, registry));
        await recovery.ReleaseAsync();
    }

    private static void CompareTransfers(AppState state, ProductRegistry registry, SemanticProjectionDifferenceCounter counts)
    {
        var service = new QuoteService(state);
        var empty = WholeTenderToolStateProjection.Project(new AppState(registry), registry);
        state.SetActive(1);
        var before = WholeTenderToolStateProjection.Project(state, registry);
        var source = state.ActiveQuote.Members.Lineage;
        Assert.True(service.TryDuplicateActiveQuote().Succeeded);
        var expected = WholeTransferProjection.Expected(before, empty, 1, 1, source, state.ActiveQuote);
        counts.Compare(2, expected, WholeTenderToolStateProjection.Project(state, registry));
        state.RemoveQuote(2);
        foreach (int? benefit in new int?[] { null, 0, 1 })
        foreach (int? member in new int?[] { null, 0, 1 })
        {
            state.SetActive(1);
            before = WholeTenderToolStateProjection.Project(state, registry);
            source = member is null ? null : state.Quotes[member.Value].Members.Lineage;
            Assert.True(service.TryAddPortedQuote(benefit, member).Succeeded);
            expected = WholeTransferProjection.Expected(before, empty, benefit, member, source, state.ActiveQuote);
            counts.Compare(3, expected, WholeTenderToolStateProjection.Project(state, registry));
            state.RemoveQuote(2);
        }
    }
}
