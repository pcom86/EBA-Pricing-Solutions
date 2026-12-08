#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Import;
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

public sealed class ExtendedFamilyEditorTests
{
    [Theory]
    [InlineData("Yes", "No", true, false)]
    [InlineData("No", "Yes", false, true)]
    [InlineData("No", "No", false, false)]
    public async Task DetailedControlsAreRenderedOnlyWhenCoverIsSelected(
        string parentsSelected,
        string familySelected,
        bool showParents,
        bool showFamily)
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var editor = new ExtendedFamilyDetailEditor(
            state, scope.ServiceProvider.GetRequiredService<CategoryMasterData>(),
            new LocalAutosaveSession(state, database.CreateRepository()));
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated(ExtendedFamilyDetailEditor.ProductCode, category.Id, true);
        state.ActiveQuote.Benefits.SetBenefitDetail(
            ExtendedFamilyDetailEditor.ProductCode,
            category.Id,
            new ExtFcBenefit
            {
                ExtParentsSelected = parentsSelected,
                ExtOtherFamSelected = familySelected
            });
        using var services = new ServiceCollection().AddLogging().AddSingleton(editor)
            .AddScoped<TenderTool.Web.Validation.ValidationState>()
            .AddSingleton<Microsoft.AspNetCore.Components.NavigationManager>(new TenderTool.Tests.Navigation.TestNavigationManager())
            .AddSingleton<Microsoft.JSInterop.IJSRuntime>(new TenderTool.Tests.Navigation.EditorNavigationFixture.FakeJavaScript())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<TenderTool.Web.Components.Benefits.ExtendedFamilyDetailEditor>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["CategoryId"] = category.Id }));
            return result.ToHtmlString();
        });
        Assert.Equal(["No", "Yes"], editor.Choices);
        Assert.Contains("Population statistics (read-only)", html);
        Assert.Equal(showParents, html.Contains("Parents band 1 start age", StringComparison.Ordinal));
        Assert.Equal(showFamily, html.Contains("Extended family band 1 start age", StringComparison.Ordinal));
        Assert.Empty(System.Text.RegularExpressions.Regex.Matches(html, "<fieldset disabled"));
        Assert.Equal(showParents || showFamily,
            html.Contains("Age bands —", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvalidBandsRetryRecoverAndExportWithoutCrossCategoryMutation()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var sqlite = new SqliteAutosaveRepository(database, new StatePersistence(registry), database.Options, database.Clock);
        var repository = new ProgressFileTestRepository(sqlite) { RejectWrites = true };
        var session = new LocalAutosaveSession(state, repository);
        var editor = new ExtendedFamilyDetailEditor(state, scope.ServiceProvider.GetRequiredService<CategoryMasterData>(), session);
        var first = state.AddCategory("Synthetic first")!;
        var second = state.AddCategory("Synthetic second")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated(ExtendedFamilyDetailEditor.ProductCode, first.Id, true);
        var original = new ExtFcBenefit { ProportionMales = 0.4m, AverageAnnualSalary = 100m };
        quote.Benefits.SetBenefitDetail(ExtendedFamilyDetailEditor.ProductCode, first.Id, original);
        Assert.Throws<InvalidOperationException>(() => editor.Load(second.Id));
        var (owner, draft) = editor.Load(first.Id);
        draft.ExtParentsSelected = "No";
        draft.ExtOtherFamSelected = "Yes";
        draft.ProportionMales = 0.9m;
        draft.ParentBands = [new AgeBand { StartAge = 30, EndAge = 64, Cover = 10000m },
            new AgeBand { StartAge = 64, EndAge = 74, Cover = 12345.5m }];
        await Assert.ThrowsAsync<AutosaveException>(() => editor.SaveAsync(first.Id, owner, draft));
        repository.RejectWrites = false;
        var issues = await editor.SaveAsync(first.Id, owner, draft);
        Assert.DoesNotContain(issues, issue => issue.Field.StartsWith("parent_bands.", StringComparison.Ordinal));
        draft.ExtParentsSelected = "Yes";
        Assert.Contains(AgeBandIntegration.ValidateExtFcBands(
            ExtendedFamilyDetailEditor.ProductCode, draft, first.Id.Value),
            issue => issue.Field.StartsWith("parent_bands.1", StringComparison.Ordinal)
            && issue.Message.Contains("overlaps", StringComparison.Ordinal));
        draft.ExtParentsSelected = "No";
        var saved = session.Current!;
        state.AddQuote().SetAllocated(ExtendedFamilyDetailEditor.ProductCode, first.Id, true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => editor.SaveAsync(first.Id, owner, draft));
        await session.ReleaseAsync();
        var restored = new AppState(registry);
        var recovery = new LocalAutosaveSession(restored, sqlite);
        await recovery.RecoverAsync(saved);
        var detail = Assert.IsType<ExtFcBenefit>(
            restored.ActiveQuote.Benefits.GetBenefitDetail(ExtendedFamilyDetailEditor.ProductCode, first.Id));
        Assert.Equal(0.4m, detail.ProportionMales);
        Assert.Equal(100m, detail.AverageAnnualSalary);
        Assert.Equal("No", detail.ExtParentsSelected);
        Assert.Equal("Yes", detail.ExtOtherFamSelected);
        Assert.Equal(7, detail.FamilyBands.Count);
        Assert.Equal("30, 64, 10000; 64, 74, 12345.5", CtrBenefitDetailReader.BandsToText(detail.ParentBands));
        var cells = CtrCatinputWriter.Write(restored, restored.ActiveQuote, registry);
        var row = CtrCatinputLayout.CatRow0 + 1;
        Assert.Equal("Yes", cells[(row, 245)]?.TextValue);
        Assert.Equal("No", cells[(row, 246)]?.TextValue);
        Assert.Equal("30, 64, 10000; 64, 74, 12345.5", cells[(row, 251)]?.TextValue);
        Assert.Null(restored.ActiveQuote.Benefits.GetBenefitDetail(ExtendedFamilyDetailEditor.ProductCode, second.Id));
        await recovery.ReleaseAsync();
    }

    [Theory]
    [InlineData("30.5", 30)]
    [InlineData("31.5", 32)]
    [InlineData("bad", null)]
    public void AgeParsingMatchesPythonCoercion(string text, int? expected) =>
        Assert.Equal(expected, ExtendedFamilyDetailEditor.ParseAge(text));

    private static async Task<ServiceProvider> CreateProviderAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        return services.BuildServiceProvider(validateScopes: true);
    }
}
