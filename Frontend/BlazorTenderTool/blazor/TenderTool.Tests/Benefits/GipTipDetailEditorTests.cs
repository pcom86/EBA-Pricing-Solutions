#nullable enable

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Benefits;

public sealed class GipTipDetailEditorTests
{
    [Theory]
    [InlineData("GIP")]
    [InlineData("TIP")]
    public async Task ValidationOnLoadDoesNotModifyPersistedBenefit(string product)
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var session = new LocalAutosaveSession(state, database.CreateRepository());
        var editor = new GipTipDetailEditor(state, scope.ServiceProvider.GetRequiredService<CategoryMasterData>(), session);
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated(product, category.Id, true);
        var existing = new GipTipBenefit();
        existing.Initial.Layers[0].Pct = -0.05m;
        state.ActiveQuote.Benefits.SetBenefitDetail(product, category.Id, existing);
        var (quote, draft) = editor.Load(product, category.Id);

        Assert.Contains(editor.Validate(product, category.Id, quote, draft), issue => issue.Field == "initial.layers[1].pct");
        draft.Initial.Layers[0].Pct = 0.25m;
        Assert.DoesNotContain(editor.Validate(product, category.Id, quote, draft), issue => issue.Field == "initial.layers[1].pct");
        Assert.Equal(-0.05m, existing.Initial.Layers[0].Pct);
    }

    [Fact]
    public async Task DisabledWaiverDetailsAreRetainedButNotValidated()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var master = scope.ServiceProvider.GetRequiredService<CategoryMasterData>();
        var detail = new GipTipBenefit
        {
            WaiverPctSpecified = "No",
            EmployerWaiver = -1m,
            EmployeeWaiver = -2m,
            Hcc = new HccWaiver
            {
                Include = "No",
                PaymentType = "Invalid",
                NominalAmount = -3m
            }
        };
        var inactive = ProductRules.CheckBenefitDetails("GIP", detail, 1000, master);
        Assert.DoesNotContain(inactive, issue => issue.Field is
            "employer_waiver" or "employee_waiver" or "hcc.payment_type" or "hcc.nominal_amount");
        Assert.Equal(-3m, detail.Hcc.NominalAmount);

        detail.WaiverPctSpecified = "Yes";
        detail.Hcc.Include = "Yes";
        var active = ProductRules.CheckBenefitDetails("GIP", detail, 1000, master);
        Assert.Contains(active, issue => issue.Field == "employer_waiver");
        Assert.Contains(active, issue => issue.Field == "hcc.payment_type");
        Assert.Contains(active, issue => issue.Field == "hcc.nominal_amount");
    }

    [Fact]
    public async Task ComponentRendersOnlyProductAppropriateSectionsFromMasterData()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var session = new LocalAutosaveSession(state, database.CreateRepository());
        var editor = new GipTipDetailEditor(
            state, scope.ServiceProvider.GetRequiredService<CategoryMasterData>(), session);
        var category = state.AddCategory("Synthetic category")!;
        state.ActiveQuote.SetAllocated("GIP", category.Id, true);
        state.ActiveQuote.SetAllocated("TIP", category.Id, true);
        state.ActiveQuote.Benefits.SetBenefitDetail(
            "GIP",
            category.Id,
            new GipTipBenefit
            {
                EmployerWaiver = 21.25m,
                EmployeeWaiver = 8.75m,
                Hcc = new HccWaiver
                {
                    Include = "No",
                    PaymentPeriodMonths = 24,
                    NominalAmount = 45678.25m
                }
            });
        state.ActiveQuote.Benefits.SetBenefitDetail(
            "TIP",
            category.Id,
            new GipTipBenefit
            {
                EmployerWaiver = 13.5m,
                EmployeeWaiver = 6.25m,
                Hcc = new HccWaiver
                {
                    Include = "No",
                    PaymentPeriodMonths = 36,
                    NominalAmount = 32109.75m
                }
            });
        using var services = new ServiceCollection().AddLogging().AddSingleton(editor)
            .AddScoped<TenderTool.Web.Validation.ValidationState>().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        async Task<string> Render(string product, string? coverType = null) => await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var values = new Dictionary<string, object?>
            {
                ["ProductCode"] = product,
                ["CategoryId"] = category.Id
            };
            if (coverType is not null) values["CoverType"] = coverType;
            var parameters = ParameterView.FromDictionary(values);
            var result = await renderer.RenderComponentAsync<
                TenderTool.Web.Components.Benefits.GipTipDetailEditor>(parameters);
            return result.ToHtmlString();
        });

        var tip = await Render("TIP");
        var gip = await Render("GIP");
        var flatTip = await Render("TIP", "Flat");
        var flatGip = await Render("GIP", "Flat");
        var salaryLinked = await Render("GIP", "Salary-linked");
        Assert.Contains("Initial period", tip);
        Assert.Contains("Premium waiver", tip);
        Assert.DoesNotContain("Extended period", tip);
        Assert.DoesNotContain("HCC waiver", tip);
        Assert.Contains("Extended period", gip);
        Assert.Contains("HCC waiver", gip);
        Assert.True(System.Text.RegularExpressions.Regex.Matches(gip, @"\bdisabled(?:=""[^""]*"")?").Count >= 3);
        Assert.Contains("Alt Occ, Any Empl", gip);
        Assert.Contains("75%", gip);
        Assert.Contains("Initial period layer 1 benefit %", flatTip);
        Assert.DoesNotContain("Initial period layer 2 benefit %", flatTip);
        Assert.DoesNotContain("Of salary band (R)", flatTip);
        Assert.DoesNotContain("Initial period layer 2 benefit %", flatGip);
        Assert.DoesNotContain("Of salary band (R)", flatGip);
        Assert.Contains("Initial period layer 4 benefit %", salaryLinked);
        Assert.Contains("Of salary band (R)", salaryLinked);
        Assert.DoesNotContain("HCC waiver", tip);
        Assert.True(System.Text.RegularExpressions.Regex.Matches(tip, @"\bdisabled(?:=""[^""]*"")?").Count >= 2);
    }

    [Fact]
    public async Task TipRejectsOtherCategoriesAndPreservesHiddenExtendedAndHccValues()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(scope.ServiceProvider.GetRequiredService<ProductRegistry>()),
            database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        var editor = new GipTipDetailEditor(
            state, scope.ServiceProvider.GetRequiredService<CategoryMasterData>(), session);
        var first = state.AddCategory("Synthetic first")!;
        var second = state.AddCategory("Synthetic second")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated("TIP", first.Id, true);
        var original = new GipTipBenefit();
        original.Extended.Layers[0].Pct = 0.42m;
        original.Hcc.NominalAmount = 123m;
        quote.Benefits.SetBenefitDetail("TIP", first.Id, original);

        Assert.Throws<ArgumentException>(() => editor.Load("FC", first.Id));
        Assert.Throws<InvalidOperationException>(() => editor.Load("TIP", second.Id));
        var (owner, draft) = editor.Load("TIP", first.Id);
        draft.Initial.Layers[0].Pct = 0.6m;
        draft.Extended.Layers[0].Pct = 0.99m;
        draft.Hcc.NominalAmount = 999m;
        Assert.Equal(0.75m, original.Initial.Layers[0].Pct);
        Assert.Empty(await editor.SaveAsync("TIP", first.Id, owner, draft));
        var saved = Assert.IsType<GipTipBenefit>(quote.Benefits.GetBenefitDetail("TIP", first.Id));
        Assert.Equal(0.6m, saved.Initial.Layers[0].Pct);
        Assert.Equal(0.42m, saved.Extended.Layers[0].Pct);
        Assert.Equal(123m, saved.Hcc.NominalAmount);
        state.AddQuote().SetAllocated("TIP", first.Id, true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => editor.SaveAsync("TIP", first.Id, owner, draft));
        await session.ReleaseAsync();
    }

    [Fact]
    public async Task GipEditsReportValidationAndRetrySQLiteSaveWithoutLosingDraft()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var sqlite = new SqliteAutosaveRepository(
            database, new StatePersistence(registry), database.Options, database.Clock);
        var repository = new ProgressFileTestRepository(sqlite) { RejectWrites = true };
        var session = new LocalAutosaveSession(state, repository);
        var editor = new GipTipDetailEditor(
            state, scope.ServiceProvider.GetRequiredService<CategoryMasterData>(), session);
        var category = state.AddCategory("Synthetic category")!;
        state.ActiveQuote.SetAllocated("GIP", category.Id, true);
        state.ActiveQuote.SetAllocated("TIP", category.Id, true);
        var (owner, draft) = editor.Load("GIP", category.Id);
        Assert.Contains("Alt Occ, Any Empl", editor.Options.ExtendedDisabilityTypes);
        draft.Initial.InitialPeriod = "Invalid period";
        draft.Extended.Layers[0].Pct = 0.55m;
        draft.Hcc.Include = "Yes";
        draft.Hcc.NominalAmount = 250m;
        await Assert.ThrowsAsync<AutosaveException>(() => editor.SaveAsync("GIP", category.Id, owner, draft));
        Assert.Equal(0.55m, draft.Extended.Layers[0].Pct);
        repository.RejectWrites = false;
        var issues = await editor.SaveAsync("GIP", category.Id, owner, draft);
        Assert.Contains(issues, issue => issue.Field == "initial.initial_period");
        var savedEntry = session.Current!;
        await session.ReleaseAsync();
        var restored = new AppState(registry);
        var recovery = new LocalAutosaveSession(restored, sqlite);
        await recovery.RecoverAsync(savedEntry);
        var detail = Assert.IsType<GipTipBenefit>(restored.ActiveQuote.Benefits.GetBenefitDetail("GIP", category.Id));
        Assert.Equal("Invalid period", detail.Initial.InitialPeriod);
        Assert.Equal(0.55m, detail.Extended.Layers[0].Pct);
        Assert.Equal(250m, detail.Hcc.NominalAmount);
        Assert.Null(restored.ActiveQuote.Benefits.GetBenefitDetail("TIP", category.Id));
        await recovery.ReleaseAsync();
    }

    private static async Task<ServiceProvider> CreateProviderAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        return services.BuildServiceProvider(validateScopes: true);
    }
}
