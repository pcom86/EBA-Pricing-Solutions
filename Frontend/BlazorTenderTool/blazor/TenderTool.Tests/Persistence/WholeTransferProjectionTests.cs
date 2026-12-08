#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class WholeTransferProjectionTests
{
    [Theory]
    [InlineData(true, null, null)]
    [InlineData(false, null, null)]
    [InlineData(false, 0, null)]
    [InlineData(false, 1, null)]
    [InlineData(false, null, 0)]
    [InlineData(false, null, 1)]
    [InlineData(false, 0, 0)]
    [InlineData(false, 0, 1)]
    [InlineData(false, 1, 0)]
    [InlineData(false, 1, 1)]
    public async Task WholeStateTransferMatchesSourceDispositions(bool copy, int? benefits, int? members)
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = WholeStateProjectionTests.CreateState(registry, false);
        foreach (var quote in state.Quotes)
            LineageEventSchemaTests.AddEvents(quote.Members.Lineage!);
        state.SetActive(1);
        var before = WholeTenderToolStateProjection.Project(state, registry);
        var empty = WholeTenderToolStateProjection.Project(new AppState(registry), registry);
        var sourceLineage = copy ? state.ActiveQuote.Members.Lineage
            : members is { } memberIndex ? state.Quotes[memberIndex].Members.Lineage : null;
        var service = new QuoteService(state);
        var result = copy ? service.TryDuplicateActiveQuote() : service.TryAddPortedQuote(benefits, members);
        Assert.True(result.Succeeded);
        var expected = WholeTransferProjection.Expected(before, empty,
            copy ? 1 : benefits, copy ? 1 : members, sourceLineage, state.ActiveQuote);
        SemanticProjectionWriter.AssertEqual(expected,
            WholeTenderToolStateProjection.Project(state, registry), copy ? "whole copy" : "whole port");
    }

    [Fact]
    public async Task ImportedPythonStatePortsUsingTheSameWholeStateContract()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = await new StatePersistence(registry).LoadStateBytesAsync(StatePersistenceTests.ReadGoldenContainer());
        state.SetActive(1);
        var before = WholeTenderToolStateProjection.Project(state, registry);
        var empty = WholeTenderToolStateProjection.Project(new AppState(registry), registry);
        var sourceLineage = state.Quotes[1].Members.Lineage;
        var result = new QuoteService(state).TryAddPortedQuote(0, 1);
        Assert.True(result.Succeeded);
        var expected = WholeTransferProjection.Expected(before, empty, 0, 1, sourceLineage, state.ActiveQuote);
        SemanticProjectionWriter.AssertEqual(expected,
            WholeTenderToolStateProjection.Project(state, registry), "imported whole port");
    }
}
