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

public sealed class SpouseGlaEditorTests
{
    [Fact]
    public async Task FieldsRejectInvalidChoicesAndDisabledEditsWithoutChangingCategories()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>().CreateSpouseGla();
        var product = Assert.IsType<SpouseGla>(
            scope.ServiceProvider.GetRequiredService<ProductRegistry>().Get("Spouse - GLA"));
        var first = state.AddCategory("Synthetic first")!;
        var second = state.AddCategory("Synthetic second")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated(product.Code, first.Id, true);
        var benefit = Assert.IsType<SpouseGlaCategory>(quote.Benefit(product.Code, first.Id));
        var fields = editor.GetFields(first.Id);
        Assert.Equal(product.Fields, fields.Select(field => field.Field));
        Assert.Equal([first], editor.GetAllocatedCategories());
        Assert.Empty(editor.GetFields(second.Id));
        var originalCover = benefit.CoverType;
        Assert.False(editor.TryEdit(second.Id, "use_sp_member_data", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "cover_type", ProductFieldValue.FromText("Not a choice")).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "use_sp_member_data", ProductFieldValue.FromText("yes")).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "deferred_retirement_age", ProductFieldValue.FromInteger(70)).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "ctc_definition", ProductFieldValue.FromText("Not a choice")).Succeeded);
        Assert.Equal(originalCover, benefit.CoverType);
        Assert.False(benefit.UseSpMemberData);
        Assert.True(editor.TryEdit(first.Id, "nra", ProductFieldValue.FromText("Custom")).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "deferred_retirals", ProductFieldValue.FromBoolean(true)).Succeeded);
        var deferredChoice = fields.Single(field => field.Field.Key == "deferred_retirement_age").Field.Choices![0];
        Assert.True(editor.TryEdit(first.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(long.Parse(deferredChoice))).Succeeded);

        var next = state.AddQuote();
        next.SetAllocated(product.Code, second.Id, true);
        Assert.Equal([second], editor.GetAllocatedCategories());
        Assert.False(editor.TryEdit(first.Id, "use_sp_member_data", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(second.Id, "use_sp_member_data", ProductFieldValue.FromBoolean(true)).Succeeded);
        state.SetActive(0);
        Assert.False(benefit.UseSpMemberData);
        Assert.Equal("Custom", benefit.NraText);
    }

    [Fact]
    public async Task SpFlagAndMemberSheetRemainIndependentAcrossCtrAndSqliteRecovery()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>().CreateSpouseGla();
        var category = state.AddCategory("Synthetic category")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated("Spouse - GLA", category.Id, true);
        Assert.True(editor.TryEdit(category.Id, "use_sp_member_data", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.Empty(quote.Members.GetSheetRows("Member Data - SP"));
        Assert.Equal("No", CtrCatinputWriter.Write(state, quote, registry)[(1, 62)]?.TextValue);
        var row = new MemberRow { Name = "Synthetic spouse", MemberRowId = "sp-1" };
        quote.Members.SetSheetRows("Member Data - SP", [row]);
        Assert.True(editor.TryEdit(category.Id, "use_sp_member_data", ProductFieldValue.FromBoolean(false)).Succeeded);
        Assert.Same(row, Assert.Single(quote.Members.GetSheetRows("Member Data - SP")));
        Assert.Equal("Yes", CtrCatinputWriter.Write(state, quote, registry)[(1, 62)]?.TextValue);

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
        Assert.False(Assert.IsType<SpouseGlaCategory>(
            recovered.ActiveQuote.Benefit("Spouse - GLA", category.Id)).UseSpMemberData);
        Assert.Equal("Synthetic spouse", Assert.Single(
            recovered.ActiveQuote.Members.GetSheetRows("Member Data - SP")).Name);
        Assert.Equal("Yes", CtrCatinputWriter.Write(
            recovered, recovered.ActiveQuote, registry)[(1, 62)]?.TextValue);
        await recovery.ReleaseAsync();
    }

    private static async Task<ServiceProvider> CreateProviderAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        return services.BuildServiceProvider(validateScopes: true);
    }
}
