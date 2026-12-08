#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Reflection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Benefits;

public sealed class OrbDetailEditorTests
{
    [Fact]
    public async Task ExistingParquetProvidesOrderedOrbOptions()
    {
        var root = TestRepositoryRoot.Find();
        var reference = await LocalOrbReferenceData.LoadAsync(
            TestRepositoryRoot.SharedOrbFile("orb_master_data.parquet"), root);
        var master = new OrbMasterData(reference);

        Assert.Equal(20, master.Fields.Count);
        Assert.Equal("benefit_structure", master.Fields[0].Key);
        Assert.Equal("N/A", master.Options("benefit_structure")[0]);
        Assert.Equal(200, master.ConditionalOptions("max_total_flex_cover", "Rand Amount").Count);
        Assert.Equal(150, master.ConditionalOptions("max_total_flex_cover", "Multiple").Count);
    }

    [Fact]
    public async Task OrbCapChoicesFollowSelectedUnit()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var autosave = new LocalAutosaveSession(state, database.CreateRepository());
        var master = new OrbMasterData(await LocalOrbReferenceData.LoadAsync(
            TestRepositoryRoot.SharedOrbFile("orb_master_data.parquet"), TestRepositoryRoot.Find()));
        var editor = new OrbDetailEditor(state, master, autosave);
        var field = master.Fields.Single(item => item.Key == "max_total_flex_cover");
        var detail = new OrbProductDetail();
        Assert.Empty(editor.Choices(field, detail));
        detail.RandOrMultiple = "Rand Amount";
        Assert.Contains("50000", editor.Choices(field, detail));
        Assert.DoesNotContain("0.1", editor.Choices(field, detail));
        detail.RandOrMultiple = "Multiple";
        Assert.Contains("0.1", editor.Choices(field, detail));
        Assert.DoesNotContain("50000", editor.Choices(field, detail));
    }

    [Fact]
    public async Task MissingSourceAndCancellationFailExplicitly()
    {
        var root = TestRepositoryRoot.Find();
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            LocalOrbReferenceData.LoadAsync("missing-orb.parquet", root));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            LocalOrbReferenceData.LoadAsync(
                TestRepositoryRoot.SharedOrbFile("orb_master_data.parquet"), root, cancellation.Token));
    }

    [Theory]
    [InlineData("GLA")]
    [InlineData("LSDB")]
    [InlineData("CI")]
    public async Task DetailSavesPerProductAndCategoryAndSurvivesRecovery(string product)
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(registry), database.Options, database.Clock);
        var autosave = new LocalAutosaveSession(state, repository);
        var master = new OrbMasterData(await LocalOrbReferenceData.LoadAsync(
            TestRepositoryRoot.SharedOrbFile("orb_master_data.parquet"), TestRepositoryRoot.Find()));
        var editor = new OrbDetailEditor(state, master, autosave);
        var first = state.AddCategory("Synthetic first")!;
        var second = state.AddCategory("Synthetic second")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated(product, first.Id, true);
        quote.SetAllocated(product, second.Id, true);
        var productCategory = Assert.IsAssignableFrom<IProductRuleCategory>(
            quote.Benefit(product, first.Id));
        productCategory.SetFieldValue("include_orb", ProductFieldValue.FromText("ORB"));
        var (owner, draft) = editor.Load(product, first.Id);
        draft.CoreCoverApplicable1 = "Yes";
        draft.CoreCoverApplicable2 = "No";
        draft.MaxLevelChange = -1.25m;
        draft.MaxVoluntaryFlex = -2.5m;
        draft.FlexCategories[0].Multiple = 3.75m;
        draft.AgeBands.Add(new OrbAgeBand { StartAge = 25m });
        draft.AgeBands.Add(new OrbAgeBand { StartAge = 20m });
        var issues = await editor.SaveAsync(product, first.Id, owner, draft);
        Assert.Contains(issues, issue => issue.Field.StartsWith("age_bands.", StringComparison.Ordinal));
        Assert.DoesNotContain(
            issues,
            issue => issue.Field is "max_level_change" or "max_voluntary_flex");
        Assert.Null(quote.Benefits.GetBenefitDetail(product, second.Id));
        var saved = autosave.Current!;
        state.AddQuote().SetAllocated(product, first.Id, true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => editor.SaveAsync(product, first.Id, owner, draft));
        await autosave.ReleaseAsync();
        var recovered = new AppState(registry);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        var detail = Assert.IsType<OrbProductDetail>(recovered.ActiveQuote.Benefits.GetBenefitDetail(product, first.Id));
        Assert.Equal("Yes", detail.CoreCoverApplicable1);
        Assert.Equal("No", detail.CoreCoverApplicable2);
        Assert.Equal(-1.25m, detail.MaxLevelChange);
        Assert.Equal(-2.5m, detail.MaxVoluntaryFlex);
        Assert.Equal(3.75m, detail.FlexCategories[0].Multiple);
        Assert.Equal([25m, 20m], detail.AgeBands.Select(band => band.StartAge));
        Assert.Null(recovered.ActiveQuote.Benefits.GetBenefitDetail(product, second.Id));
        await recovery.ReleaseAsync();
    }

    [Fact]
    public async Task ComponentShowsMasterChoicesAndPythonGates()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var session = new LocalAutosaveSession(state, database.CreateRepository());
        var master = new OrbMasterData(await LocalOrbReferenceData.LoadAsync(
            TestRepositoryRoot.SharedOrbFile("orb_master_data.parquet"), TestRepositoryRoot.Find()));
        var editor = new OrbDetailEditor(state, master, session);
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);
        var gla = Assert.IsAssignableFrom<IProductRuleCategory>(state.ActiveQuote.Benefit("GLA", category.Id));
        gla.SetFieldValue("include_orb", ProductFieldValue.FromText("ORB"));
        state.ActiveQuote.Benefits.SetBenefitDetail("GLA", category.Id, new OrbProductDetail
        {
            BenefitStructure = "Optional Insurance with Flex Options",
            AgeDefinition = "Specified Date",
            RandOrMultiple = "Multiple",
            FlexCategories = [new() { Label = "A", Multiple = -1m }]
        });
        using var renderingServices = new ServiceCollection().AddLogging().AddSingleton(editor)
            .AddScoped<TenderTool.Web.Validation.ValidationState>()
            .AddSingleton<Microsoft.AspNetCore.Components.NavigationManager>(new TenderTool.Tests.Navigation.TestNavigationManager())
            .AddSingleton<Microsoft.JSInterop.IJSRuntime>(new TenderTool.Tests.Navigation.EditorNavigationFixture.FakeJavaScript())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(renderingServices, renderingServices.GetRequiredService<ILoggerFactory>());
        async Task<string> Render(string include) => await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<TenderTool.Web.Components.Benefits.OrbDetailEditor>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    ["ProductCode"] = "GLA", ["CategoryId"] = category.Id, ["IncludeOrb"] = include
                }));
            return result.ToHtmlString();
        });
        Assert.DoesNotContain("ORB details", await Render("No"));
        var html = await Render("ORB");
        Assert.Contains("Flexible Risk Benefits Inputs", html);
        Assert.Contains("Specified Date Info - Day", html);
        Assert.Contains(">0.1</option>", html);
        Assert.DoesNotContain(">50000</option>", html);
        Assert.Contains("Core Cover Applicable? (1st occurrence)", html);
        Assert.Contains("Core Cover Applicable? (2nd occurrence)", html);
        Assert.Contains("FLEX multiple must not be negative.", html);
        Assert.Contains("aria-invalid=\"true\"", html);
        var detail = Assert.IsType<OrbProductDetail>(state.ActiveQuote.Benefits.GetBenefitDetail("GLA", category.Id));
        detail.AgeDefinition = "Invalid choice";
        var invalid = await Render("ORB");
        var invalidChoice = System.Text.RegularExpressions.Regex.Match(invalid,
            """<select[^>]*data-validation-path="age_definition"[^>]*>""").Value;
        Assert.Contains("aria-invalid=\"true\"", invalidChoice);
        Assert.Matches("""<button[^>]*>age_definition: """, invalid);
        detail.AgeDefinition = "Specified Date";
        var corrected = await Render("ORB");
        var correctedChoice = System.Text.RegularExpressions.Regex.Match(corrected,
            """<select[^>]*data-validation-path="age_definition"[^>]*>""").Value;
        Assert.NotEmpty(correctedChoice);
        Assert.DoesNotContain("aria-invalid", correctedChoice);
    }

    [Theory]
    [InlineData("-1", false)]
    [InlineData("-0.01", false)]
    [InlineData("0", true)]
    [InlineData("1.25", true)]
    [InlineData("1000000000", true)]
    public async Task FlexMultipleUsesOwnerApprovedNonNegativeRule(string text, bool valid)
    {
        var master = new OrbMasterData(await LocalOrbReferenceData.LoadAsync(
            TestRepositoryRoot.SharedOrbFile("orb_master_data.parquet"), TestRepositoryRoot.Find()));
        var category = new ProductRuleCategory();
        category.SetFieldValue("include_orb", ProductFieldValue.FromText("ORB"));
        var detail = new OrbProductDetail { BenefitStructure = "Optional Insurance with Flex Options" };
        detail.FlexCategories[0].Multiple = OrbDetailEditor.ParseNumber(text);
        detail.MaxLevelChange = -2.5m;
        detail.MaxVoluntaryFlex = -1.25m;

        var issues = ProductRules.CheckOrbFields("GLA", detail, 1000, category, master);

        Assert.Equal(!valid, issues.Any(issue => issue.Field.StartsWith("flex_categories.", StringComparison.Ordinal)));
        Assert.DoesNotContain(issues, issue => issue.Field is "max_level_change" or "max_voluntary_flex");
    }

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData(".")]
    [InlineData("not a number")]
    [InlineData("-0.01")]
    [InlineData("1000000001")]
    [InlineData("1.23456")]
    public void IncompleteFlexEditRetainsPreviousValue(string text)
    {
        var detail = new OrbProductDetail();
        detail.FlexCategories[0].Multiple = 7m;

        Assert.False(OrbDetailEditor.TrySetFlexMultiple(detail, 0, text));
        Assert.Equal(7m, detail.FlexCategories[0].Multiple);
        Assert.True(OrbDetailEditor.TrySetFlexMultiple(detail, 0, "0"));
        Assert.Equal(0m, detail.FlexCategories[0].Multiple);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData(".")]
    [InlineData("invalid")]
    [InlineData("-1")]
    [InlineData("1000000001")]
    [InlineData("1.23456")]
    public void IncompleteAgeBandEditRetainsPreviousValue(string text)
    {
        var values = new List<decimal?> { 30m, 45m };

        Assert.False(OrbDetailEditor.TrySetAgeBand(values, 0, text));
        Assert.Equal([30m, 45m], values);
        Assert.True(OrbDetailEditor.TrySetAgeBand(values, 0, "35"));
        Assert.Equal([35m, 45m], values);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1.2345")]
    [InlineData("1000000000")]
    public void ValidTableEditorBoundaryIsAccepted(string text)
    {
        var detail = new OrbProductDetail();
        var ages = new List<decimal?> { null };
        Assert.True(OrbDetailEditor.TrySetFlexMultiple(detail, 0, text));
        Assert.True(OrbDetailEditor.TrySetAgeBand(ages, 0, text));
        Assert.Equal(detail.FlexCategories[0].Multiple, ages[0]);
    }

    [Fact]
    public async Task FlushingFocusedTableDraftCommitsValidValueAndRetainsInvalidValueInRecovery()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(registry), database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        var master = new OrbMasterData(await LocalOrbReferenceData.LoadAsync(
            TestRepositoryRoot.SharedOrbFile("orb_master_data.parquet"), TestRepositoryRoot.Find()));
        var editor = new OrbDetailEditor(state, master, session);
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);
        state.ActiveQuote.Benefits.SetBenefitDetail("GLA", category.Id, new OrbProductDetail
        {
            FlexCategories = [new() { Label = "A", Multiple = 7m }],
            AgeBands = [new() { StartAge = 30m }]
        });
        var component = new TenderTool.Web.Components.Benefits.OrbDetailEditor();
        ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["ProductCode"] = "GLA", ["CategoryId"] = category.Id, ["IncludeOrb"] = "ORB"
        }).SetParameterProperties(component);
        var type = component.GetType();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        type.GetProperty("Editor", flags)!.SetValue(component, editor);
        type.GetProperty("Logger", flags)!.SetValue(component,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<TenderTool.Web.Components.Benefits.OrbDetailEditor>.Instance);
        type.GetMethod("OnParametersSet", flags)!.Invoke(component, null);
        type.GetMethod("SetFlexInput", flags)!.Invoke(component, [0, new ChangeEventArgs { Value = "2.125" }]);
        Assert.True(await component.FlushAsync());
        type.GetMethod("SetAgeInput", flags)!.Invoke(component, [0, new ChangeEventArgs { Value = "." }]);
        Assert.True(await component.FlushAsync());
        var saved = session.Current!;
        await component.DisposeAsync();
        await session.ReleaseAsync();
        var restored = new AppState(registry);
        var recovery = new LocalAutosaveSession(restored, repository);
        await recovery.RecoverAsync(saved);
        var detail = Assert.IsType<OrbProductDetail>(
            restored.ActiveQuote.Benefits.GetBenefitDetail("GLA", category.Id));
        Assert.Equal(2.125m, detail.FlexCategories[0].Multiple);
        Assert.Equal(30m, detail.AgeBands[0].StartAge);
        await recovery.ReleaseAsync();
    }

    [Fact]
    public async Task InactiveOrbAgeBandsSurviveRecoveryAndDoNotBlockValidation()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection().AddTenderToolApplication()
            .AddLocalProducts(references).BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var master = new OrbMasterData(await LocalOrbReferenceData.LoadAsync(
            TestRepositoryRoot.SharedOrbFile("orb_master_data.parquet"), TestRepositoryRoot.Find()));
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(database, new StatePersistence(registry), database.Options, database.Clock);
        var autosave = new LocalAutosaveSession(state, repository);
        var editor = new OrbDetailEditor(state, master, autosave);
        var id = state.AddCategory("Synthetic")!.Id;
        var quote = state.ActiveQuote;
        quote.SetAllocated("GLA", id, true);
        var category = Assert.IsAssignableFrom<IProductRuleCategory>(quote.Benefit("GLA", id));
        category.SetFieldValue("include_orb", ProductFieldValue.FromText("ORB"));
        var (owner, draft) = editor.Load("GLA", id);
        draft.AgeBands = [new() { StartAge = 30 }, new() { StartAge = 20 }];
        draft.BenefitStructure = "Optional Insurance with Flex Options";
        draft.FlexCategories[0].Multiple = -0.01m;
        Assert.Contains(await editor.SaveAsync("GLA", id, owner, draft), issue => issue.Field.StartsWith("age_bands.", StringComparison.Ordinal));
        Assert.Contains(await editor.SaveAsync("GLA", id, owner, draft), issue => issue.Field == "flex_categories.0.multiple");

        category.SetFieldValue("include_orb", ProductFieldValue.FromText("No"));
        Assert.DoesNotContain(await editor.SaveAsync("GLA", id, owner, draft), issue => issue.Field.StartsWith("age_bands.", StringComparison.Ordinal));
        Assert.DoesNotContain(Validation.ValidateQuote(quote, state.Categories, new CategoryMasterData(references), master, false),
            issue => issue.Field.StartsWith("age_bands.", StringComparison.Ordinal));
        var saved = autosave.Current!;
        await autosave.ReleaseAsync();
        var restored = new AppState(registry);
        var recovery = new LocalAutosaveSession(restored, repository);
        await recovery.RecoverAsync(saved);
        var restoredCategory = Assert.IsAssignableFrom<IProductRuleCategory>(restored.ActiveQuote.Benefit("GLA", id));
        var restoredDetail = Assert.IsType<OrbProductDetail>(restored.ActiveQuote.Benefits.GetBenefitDetail("GLA", id));
        Assert.Equal([30m, 20m], restoredDetail.AgeBands.Select(band => band.StartAge));
        Assert.Equal(-0.01m, restoredDetail.FlexCategories[0].Multiple);
        restoredCategory.SetFieldValue("include_orb", ProductFieldValue.FromText("ORB"));
        Assert.Contains(Validation.ValidateQuote(restored.ActiveQuote, restored.Categories, new CategoryMasterData(references), master, false),
            issue => issue.Field.StartsWith("age_bands.", StringComparison.Ordinal));
        Assert.Contains(Validation.ValidateQuote(restored.ActiveQuote, restored.Categories, new CategoryMasterData(references), master, false),
            issue => issue.Field == "flex_categories.0.multiple");
        await recovery.ReleaseAsync();
    }

}
