#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Import;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Benefits;

public sealed class ScIncomeEditorTests
{
    private const string Code = "Spouses & Children's Income Cover";

    [Fact]
    public async Task RegisteredFieldsEnforceChoicesGatesAndQuoteAllocation()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>().CreateScIncome();
        var product = Assert.IsType<ScIncome>(scope.ServiceProvider.GetRequiredService<ProductRegistry>().Get(Code));
        var first = state.AddCategory("Synthetic first")!;
        var second = state.AddCategory("Synthetic second")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated(Code, first.Id, true);
        var benefit = Assert.IsType<ScIncomeCategory>(quote.Benefit(Code, first.Id));
        var fields = editor.GetFields(first.Id);
        Assert.Equal(product.Fields, fields.Select(field => field.Field));
        Assert.Equal([first], editor.GetAllocatedCategories());
        Assert.Equal(["Cover in member data"], fields.Single(field => field.Field.Key == "cover_type").Field.Choices);
        Assert.False(fields.Single(field => field.Field.Key == "deferred_retirement_age").IsEnabled);
        Assert.Empty(editor.GetFields(second.Id));
        Assert.False(editor.TryEdit(second.Id, "include_conversion_option", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "cover_type", ProductFieldValue.FromText("Not a choice")).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "deferred_retirals", ProductFieldValue.FromText("yes")).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "deferred_retirement_age", ProductFieldValue.FromInteger(70)).Succeeded);
        Assert.Equal("Cover in member data", benefit.CoverType);
        Assert.False(benefit.DeferredRetirals);
        Assert.True(editor.TryEdit(first.Id, "nra", ProductFieldValue.FromText("Custom")).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "deferred_retirals", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.GetFields(first.Id).Single(field => field.Field.Key == "deferred_retirement_age").IsEnabled);
        Assert.False(editor.TryEdit(first.Id, "deferred_retirement_age", ProductFieldValue.FromInteger(10)).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "deferred_retirement_age", ProductFieldValue.FromInteger(70)).Succeeded);
        var next = state.AddQuote();
        next.SetAllocated(Code, second.Id, true);
        Assert.Equal([second], editor.GetAllocatedCategories());
        Assert.True(editor.TryEdit(second.Id, "include_conversion_option", ProductFieldValue.FromBoolean(true)).Succeeded);
        state.SetActive(0);
        Assert.False(benefit.IncludeConversionOption);
        Assert.Equal("Custom", benefit.NraText);
    }

    [Fact]
    public async Task RecoveryAndExportPreserveEmptyAndPopulatedMemberBooks()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>().CreateScIncome();
        var category = state.AddCategory("Synthetic category")!;
        var empty = state.ActiveQuote;
        empty.SetAllocated(Code, category.Id, true);
        Assert.True(editor.TryEdit(category.Id, "include_cover_to_continue", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.Empty(empty.Members.MemberSheetNames);
        Assert.Equal("Cover in member data", CtrCatinputWriter.Write(state, empty, registry)[(4, 129)]?.TextValue);
        var populated = state.AddQuote();
        populated.SetAllocated(Code, category.Id, true);
        var row = new MemberRow { Name = "Synthetic member", MemberRowId = "gla-1" };
        populated.Members.SetSheetRows("Member Data - GLA", [row]);
        Assert.True(editor.TryEdit(category.Id, "include_conversion_option", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.Same(row, Assert.Single(populated.Members.GetSheetRows("Member Data - GLA")));
        Assert.Equal(["Member Data - GLA"], populated.Members.MemberSheetNames);
        Assert.Null(populated.Members.Lineage);
        Assert.Equal("Cover in member data", CtrCatinputWriter.Write(state, populated, registry)[(4, 129)]?.TextValue);

        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(registry), database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState(registry);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        Assert.Empty(recovered.Quotes[0].Members.MemberSheetNames);
        Assert.True(Assert.IsType<ScIncomeCategory>(recovered.Quotes[0].Benefit(Code, category.Id)).IncludeCoverToContinue);
        Assert.True(Assert.IsType<ScIncomeCategory>(recovered.Quotes[1].Benefit(Code, category.Id)).IncludeConversionOption);
        Assert.Equal("Synthetic member", Assert.Single(
            recovered.Quotes[1].Members.GetSheetRows("Member Data - GLA")).Name);
        Assert.Equal(["Member Data - GLA"], recovered.Quotes[1].Members.MemberSheetNames);
        Assert.Equal("Cover in member data", CtrCatinputWriter.Write(
            recovered, recovered.Quotes[1], registry)[(4, 129)]?.TextValue);
        await recovery.ReleaseAsync();
    }

    private static async Task<ServiceProvider> CreateProviderAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        return services.BuildServiceProvider(validateScopes: true);
    }
}
