#nullable enable

using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using TenderTool.Application.Claims;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Claims;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Progress;
using TenderTool.Web.Components.Claims;
using TenderTool.Web.Components.Quotes;

namespace TenderTool.Tests.Claims;

public sealed class ClaimsWorkflowTests
{
    [Fact]
    public async Task ProductAliasesInsurerNamesAndPolicyAreReviewedSeparately()
    {
        using var provider = await ProductProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = SelectedState(registry);
        var review = new ClaimsExperienceReview(registry, Settings(), new TestClock());
        var history = Complete();
        history.ProductCode = "group life assurance";
        history.Periods[0].Insurer = "  insurer a  ";
        state.ActiveQuote.ClaimsHistories.Add(history);
        var result = review.Review(state.ActiveQuote);
        Assert.True(result.ClaimsRequirementsMet);
        Assert.DoesNotContain(result.Findings, f => f.Code == "insurer-change");

        history.Periods[0].Insurer = "Insurer AA";
        Assert.Contains(review.Review(state.ActiveQuote).Findings, f => f.Code == "insurer-change");
        history.Periods[0].Insurer = "Insurer A";
        var category = state.Categories.Items[0].Id;
        state.ActiveQuote.SetAllocated("GIP", category, true);
        result = review.Review(state.ActiveQuote);
        Assert.Contains(result.Findings, f => f.ProductCode == "GIP" && f.Code == "history-missing-or-duplicate");
        state.ActiveQuote.ClaimsHistories.Add(new ClaimsProductHistory { ProductCode = "Unknown product" });
        Assert.Contains(review.Review(state.ActiveQuote).Findings, f => f.Code == "unknown-product");
    }

    [Fact]
    public async Task DraftEditsPersistAndFindingsRemainVisibleAfterSqliteRecovery()
    {
        using var provider = await ProductProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = SelectedState(registry);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(registry), database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        var editor = new ClaimsExperienceEditor(state, registry, session);
        var review = new ClaimsExperienceReview(registry, Settings(), new TestClock());
        var draft = Complete();
        draft.Periods.RemoveAt(0);
        await editor.SaveAsync(state.ActiveQuote, draft);
        Assert.False(review.Review(state.ActiveQuote).ClaimsRequirementsMet);

        var saved = session.Current!;
        await session.ReleaseAsync();
        var restored = new AppState(registry);
        var recovery = new LocalAutosaveSession(restored, repository);
        await recovery.RecoverAsync(saved);
        var finding = Assert.Single(review.Review(restored.ActiveQuote).Findings, f => f.Code == "minimum-periods");
        Assert.Contains("4 valid", finding.Message);
        var recoveredEditor = new ClaimsExperienceEditor(restored, registry, recovery);
        var revised = recoveredEditor.Load(restored.ActiveQuote, "GLA");
        revised.Periods.Insert(0, Complete().Periods[0]);
        await recoveredEditor.SaveAsync(restored.ActiveQuote, revised);
        Assert.True(review.Review(restored.ActiveQuote).ClaimsRequirementsMet);
        await recovery.ReleaseAsync();
    }

    [Fact]
    public async Task PanelGroupsProductsAndShowsBlockingFindingsAndLabels()
    {
        using var provider = await ProductProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = SelectedState(registry);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var session = new LocalAutosaveSession(state, database.CreateRepository());
        var review = new ClaimsExperienceReview(registry, Settings(), new TestClock());
        using var services = new ServiceCollection().AddLogging()
            .AddSingleton(review).AddSingleton(new QuoteService(state))
            .AddSingleton(new ClaimsExperienceEditor(state, registry, session)).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ClaimsExperiencePanel>()).ToHtmlString());
        Assert.Contains("not claims-ready", html);
        Assert.Contains("Claims experience has not been supplied for GLA", html);
        Assert.Contains("Current insurer", html);
        Assert.Contains("Experience produced on", html);
        Assert.Contains("Add period", html);
    }

    [Fact]
    public async Task FailedAutosaveDoesNotPresentUnsavedDataAsReady()
    {
        using var provider = await ProductProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = SelectedState(registry);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new ProgressFileTestRepository(database.CreateRepository()) { RejectWrites = true };
        var session = new LocalAutosaveSession(state, repository);
        var editor = new ClaimsExperienceEditor(state, registry, session);
        await Assert.ThrowsAsync<AutosaveException>(() => editor.SaveAsync(state.ActiveQuote, Complete()));
        Assert.Empty(state.ActiveQuote.ClaimsHistories);
        var review = new ClaimsExperienceReview(registry, Settings(), new TestClock());
        Assert.False(review.Review(state.ActiveQuote).ClaimsRequirementsMet);
    }

    [Fact]
    public async Task UnselectedProductWarningRemainsAfterRecovery()
    {
        using var provider = await ProductProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = SelectedState(registry);
        state.ActiveQuote.ClaimsHistories.Add(Complete());
        state.ActiveQuote.ClaimsHistories.Add(new ClaimsProductHistory { ProductCode = "GIP" });
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(registry), database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var restored = new AppState(registry);
        var recovery = new LocalAutosaveSession(restored, repository);
        await recovery.RecoverAsync(saved);
        var review = new ClaimsExperienceReview(registry, Settings(), new TestClock());
        Assert.Contains(review.Review(restored.ActiveQuote).Findings,
            f => f.ProductCode == "GIP" && f.Code == "product-not-selected"
                && f.Severity == ClaimsFindingSeverity.Warning);
        await recovery.ReleaseAsync();
    }

    [Fact]
    public async Task ProductEditorHandlesAddingRemovingAndInsurerSelection()
    {
        using var provider = await ProductProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = SelectedState(registry);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(registry), database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        using var services = new ServiceCollection().AddLogging()
            .AddSingleton(new ClaimsExperienceEditor(state, registry, session)).BuildServiceProvider();
        await using var renderer = new ClaimsComponentRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var id = renderer.Attach<ClaimsProductEditor>();
            await renderer.RenderAsync(id, ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                ["Quote"] = state.ActiveQuote, ["Product"] = registry.Get("GLA")!
            }));
            await renderer.ClickAsync(id, "Add period");
            await renderer.ClickAsync(id, "Add period");
            Assert.Contains("Period 2", string.Concat(renderer.Text(id)));
            await renderer.ChangeInputAsync(id, "Insurer", 1, "Second insurer");
            await renderer.ClickAsync(id, "Remove period 1");
            Assert.DoesNotContain("Period 2", string.Concat(renderer.Text(id)));
            await renderer.ChangeSelectAsync(id, "false");
            await renderer.ClickAsync(id, "Save claims experience");
        });
        var saved = Assert.Single(state.ActiveQuote.ClaimsHistories);
        Assert.False(saved.InsurerChanged);
        Assert.Equal("Second insurer", Assert.Single(saved.Periods).Insurer);
        await session.ReleaseAsync();
    }

    [Fact]
    public async Task CtrHandoffWarnsAboutEachQuoteWithUnmetClaimsRequirements()
    {
        using var provider = await ProductProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = SelectedState(registry);
        state.ActiveQuote.ClaimsHistories.Add(Complete());
        state.AddQuote();
        var review = new ClaimsExperienceReview(registry, Settings(), new TestClock());
        using var services = new ServiceCollection().AddLogging()
            .AddSingleton(state).AddSingleton(registry).AddSingleton(review)
            .AddSingleton<IJSRuntime>(new UnusedJavaScript()).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<CtrDownloadPanel>()).ToHtmlString());
        Assert.Contains("Claims requirements are incomplete for:", html);
        Assert.Contains("Quote 2", html);
        Assert.DoesNotContain("Quote 1", html);
        Assert.Contains("CTR downloads do not confirm pricing readiness", html);
    }

    private static async Task<ServiceProvider> ProductProvider() =>
        new ServiceCollection().AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();

    private static AppState SelectedState(ProductRegistry registry)
    {
        var state = new AppState(registry);
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);
        return state;
    }

    private static ClaimsRuleSettings Settings() => new()
    {
        RecencyBasis = ClaimsRecencyBasis.ExperienceProducedOn,
        ProductApplicability = new Dictionary<string, ClaimsProductRule>
        {
            ["GLA"] = new() { RequiresHistory = true },
            ["GIP"] = new() { RequiresHistory = true }
        }
    };

    private static ClaimsProductHistory Complete() => new()
    {
        ProductCode = "GLA", CurrentInsurer = "Insurer A", InsurerChanged = false,
        ExperienceProducedOn = new(2026, 11, 1),
        Periods = Enumerable.Range(0, 5).Select(index =>
        {
            var start = new DateOnly(2025, 1, 1).AddMonths(index);
            return new ClaimsPeriod
            {
                Insurer = "Insurer A", Start = start, End = start.AddMonths(1).AddDays(-1), Paid = 0m
            };
        }).ToList()
    };

    private sealed class TestClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class UnusedJavaScript : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript must not run while rendering.");
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken token, object?[]? args) =>
            throw new InvalidOperationException("JavaScript must not run while rendering.");
    }
}
