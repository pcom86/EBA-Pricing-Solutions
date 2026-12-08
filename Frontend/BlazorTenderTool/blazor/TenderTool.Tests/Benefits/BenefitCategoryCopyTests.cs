#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Progress;
using TenderTool.Web.Components.Benefits;

namespace TenderTool.Tests.Benefits;

public sealed class BenefitCategoryCopyTests
{
    [Fact]
    public async Task NextUsesSharedOrderAndRejectsStaleSourceTargetAndQuote()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var action = scope.ServiceProvider.GetRequiredService<BenefitCategoryCopyAction>();
        var first = state.AddCategory("First")!;
        var skipped = state.AddCategory("Skipped")!;
        var last = state.AddCategory("Last")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated("GLA", first.Id, true);
        quote.SetAllocated("GLA", last.Id, true);
        Assert.Equal(last.Id, action.Next("GLA", first.Id.Value)?.Id);
        Assert.Null(action.Next("GLA", last.Id.Value));
        Assert.Null(action.Next("GLA", skipped.Id.Value));
        Assert.False(action.TryCopy("GLA", quote, first.Id.Value, skipped.Id.Value));
        quote.SetAllocated("GLA", last.Id, false);
        Assert.False(action.TryCopy("GLA", quote, first.Id.Value, last.Id.Value));
        quote.SetAllocated("GLA", last.Id, true);
        state.AddQuote();
        Assert.False(action.TryCopy("GLA", quote, first.Id.Value, last.Id.Value));
    }

    [Fact]
    public async Task ControlDisplaysNextTargetAndDisablesWhenNoneExists()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var first = state.AddCategory("First")!;
        var second = state.AddCategory("Second")!;
        state.ActiveQuote.SetAllocated("GLA", first.Id, true);
        state.ActiveQuote.SetAllocated("GLA", second.Id, true);
        using var services = new ServiceCollection().AddLogging()
            .AddSingleton(scope.ServiceProvider.GetRequiredService<BenefitCategoryCopyAction>())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        async Task<string> Render(int? source) => await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<BenefitCategoryCopyControl>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    ["ProductCode"] = "GLA", ["SourceCode"] = source,
                    ["Prepare"] = new Func<Task<bool>>(() => Task.FromResult(true)),
                    ["Execute"] = new Func<Func<Task>, Task>(action => action())
                }));
            return result.ToHtmlString();
        });
        Assert.Contains("Second", await Render(first.Id.Value));
        Assert.Contains("disabled", await Render(second.Id.Value));
        Assert.Contains("disabled", await Render(null));
    }

    [Theory]
    [InlineData("GIP")]
    [InlineData("Extended Family Cover")]
    [InlineData("GLA")]
    public async Task CopySurvivesFailedSaveRetryAndSqliteRecovery(string product)
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var action = scope.ServiceProvider.GetRequiredService<BenefitCategoryCopyAction>();
        var first = state.AddCategory("First")!;
        var second = state.AddCategory("Second")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated(product, first.Id, true);
        quote.SetAllocated(product, second.Id, true);
        quote.SetLocked(product, second.Id, true);
        quote.Benefits.SetBenefitDetail(product, first.Id, Detail(product));
        if (product == "GLA")
            Assert.IsType<GlaCategory>(quote.Benefit(product, first.Id)).BenefitMultiple = 4.5m;
        var otherQuote = state.AddQuote();
        otherQuote.SetAllocated(product, second.Id, true);
        state.SetActive(0);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var sqlite = new SqliteAutosaveRepository(database, new StatePersistence(registry), database.Options, database.Clock);
        var failing = new ProgressFileTestRepository(sqlite) { RejectWrites = true };
        var session = new LocalAutosaveSession(state, failing);
        Assert.True(action.TryCopy(product, quote, first.Id.Value, second.Id.Value));
        await Assert.ThrowsAsync<AutosaveException>(() => session.SaveAsync());
        failing.RejectWrites = false;
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState(registry);
        var recovery = new LocalAutosaveSession(recovered, sqlite);
        await recovery.RecoverAsync(saved);
        Assert.True(recovered.ActiveQuote.IsLocked(product, second.Id));
        Assert.NotNull(recovered.ActiveQuote.Benefits.GetBenefitDetail(product, first.Id));
        var copied = recovered.ActiveQuote.Benefits.GetBenefitDetail(product, second.Id);
        switch (product)
        {
            case "GIP":
                Assert.Equal(0.65m, Assert.IsType<GipTipBenefit>(copied).Initial.Layers[0].Pct);
                break;
            case "Extended Family Cover":
                Assert.Equal(66, Assert.IsType<ExtFcBenefit>(copied).ParentBands[1].StartAge);
                break;
            default:
                Assert.Equal(25m, Assert.IsType<OrbProductDetail>(copied).AgeBands[0].StartAge);
                Assert.Equal(4.5m, Assert.IsType<GlaCategory>(recovered.ActiveQuote.Benefit(product, second.Id)).BenefitMultiple);
                break;
        }
        Assert.NotSame(recovered.ActiveQuote.Benefits.GetBenefitDetail(product, first.Id),
            copied);
        Assert.Null(recovered.Quotes[1].Benefits.GetBenefitDetail(product, second.Id));
        await recovery.ReleaseAsync();
    }

    private static TenderTool.Domain.Quotes.IBenefitValue Detail(string product) => product switch
    {
        "GIP" => new GipTipBenefit { Initial = new PeriodDef { Layers = [new BenefitLayer { Pct = 0.65m }] } },
        "Extended Family Cover" => new ExtFcBenefit { ParentBands = [new AgeBand(), new AgeBand { StartAge = 66 }] },
        _ => new OrbProductDetail { AgeBands = [new OrbAgeBand { StartAge = 25 }] }
    };

    private static async Task<ServiceProvider> CreateProviderAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        return services.BuildServiceProvider(validateScopes: true);
    }
}
