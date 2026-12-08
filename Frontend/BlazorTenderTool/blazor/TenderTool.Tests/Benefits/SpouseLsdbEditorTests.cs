#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Import;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;
using TenderTool.Tests.Persistence;

namespace TenderTool.Tests.Benefits;

public sealed class SpouseLsdbEditorTests
{
    [Fact]
    public async Task TypedEditsPreserveChoicesBooleansAndDisabledValues()
    {
        var (state, products, editor) = await CreateEditorAsync();
        var category = state.AddCategory("Allocated")!;
        var other = state.AddCategory("Unallocated")!;
        Assert.Empty(editor.GetAllocatedCategories());
        state.ActiveQuote.SetAllocated("Spouse - LSDB", category.Id, true);
        var benefit = Assert.IsType<SpouseLsdbCategory>(
            state.ActiveQuote.Benefit("Spouse - LSDB", category.Id));
        Assert.Equal(products.Get("Spouse - LSDB")!.Fields,
            editor.GetFields(category.Id).Select(field => field.Field));
        Assert.False(editor.TryEdit(other.Id, "nra", ProductFieldValue.FromInteger(60)).Succeeded);
        Assert.False(editor.TryEdit(category.Id, "deferred_retirals",
            ProductFieldValue.FromText("true")).Succeeded);

        foreach (var key in new[] { "deferred_retirals", "include_cover_to_continue" })
        {
            Assert.True(editor.TryEdit(category.Id, key, ProductFieldValue.FromBoolean(true)).Succeeded);
            Assert.True(editor.GetFields(category.Id).Single(field => field.Field.Key == key).Value!.Value.BooleanValue);
            Assert.True(editor.TryEdit(category.Id, key, ProductFieldValue.FromBoolean(false)).Succeeded);
            Assert.False(editor.GetFields(category.Id).Single(field => field.Field.Key == key).Value!.Value.BooleanValue);
        }

        Assert.False(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(71)).Succeeded);
        Assert.False(editor.TryEdit(category.Id, "include_conversion_option",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.False(editor.TryEdit(category.Id, "ctc_definition",
            ProductFieldValue.FromText("Own occupation")).Succeeded);
        Assert.Equal(70, benefit.DeferredRetirementAge);
        Assert.True(editor.TryEdit(category.Id, "deferred_retirals",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(75)).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "deferred_retirals",
            ProductFieldValue.FromBoolean(false)).Succeeded);
        Assert.Equal(75, benefit.DeferredRetirementAge);
        Assert.False(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(75)).Succeeded);
        Assert.False(editor.TryEdit(category.Id, "nra", ProductFieldValue.FromText("not a choice")).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "nra", ProductFieldValue.FromText("Custom")).Succeeded);
        Assert.DoesNotContain(editor.GetValidationIssues(category.Id), issue => issue.Field == "nra");
        Assert.True(benefit.TryGetFieldValue("nra", out var custom));
        Assert.Equal(ProductFieldValue.FromText("Custom"), custom);
        Assert.True(editor.TryEdit(category.Id, "nra", ProductFieldValue.FromNumber(60m)).Succeeded);
        Assert.Equal(60m, benefit.Nra);
        Assert.True(benefit.TryGetFieldValue("nra", out var numeric));
        Assert.Equal(ProductFieldValue.FromNumber(60m), numeric);
    }

    [Fact]
    public async Task CustomAndNumericNraSurviveStateRoundTripAndQuoteIsolation()
    {
        var (state, products, editor) = await CreateEditorAsync();
        var category = state.AddCategory("Synthetic")!;
        var first = state.ActiveQuote;
        first.SetAllocated("Spouse - LSDB", category.Id, true);
        var second = state.AddQuote();
        second.SetAllocated("Spouse - LSDB", category.Id, true);
        state.SetActive(0);
        Assert.True(editor.TryEdit(category.Id, "nra", ProductFieldValue.FromText("Custom")).Succeeded);
        state.SetActive(1);
        Assert.True(editor.TryEdit(category.Id, "nra", ProductFieldValue.FromNumber(60m)).Succeeded);

        var persistence = new StatePersistence(products);
        var restored = persistence.LoadStateJson(persistence.SaveStateJson(state));
        var firstBenefit = Assert.IsType<SpouseLsdbCategory>(
            restored.Quotes[0].Benefit("Spouse - LSDB", category.Id));
        var secondBenefit = Assert.IsType<SpouseLsdbCategory>(
            restored.Quotes[1].Benefit("Spouse - LSDB", category.Id));
        Assert.True(firstBenefit.TryGetFieldValue("nra", out var custom));
        Assert.Equal(ProductFieldValue.FromText("Custom"), custom);
        Assert.False(firstBenefit.HasField("include_conversion_option"));
        Assert.False(firstBenefit.HasField("ctc_definition"));
        Assert.False(firstBenefit.TryGetFieldValue("include_conversion_option", out _));
        Assert.False(firstBenefit.TryGetFieldValue("ctc_definition", out _));
        Assert.True(secondBenefit.TryGetFieldValue("nra", out var numeric));
        Assert.Equal(ProductFieldValue.FromNumber(60m), numeric);
        Assert.DoesNotContain(
            products.Get("Spouse - LSDB")!.Fields,
            field => field.Key is "include_conversion_option" or "ctc_definition");
    }

    [Fact]
    public async Task SqliteRecoveryRetainsCustomNraAndBoolean()
    {
        var (state, products, editor) = await CreateEditorAsync();
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("Spouse - LSDB", category.Id, true);
        Assert.True(editor.TryEdit(category.Id, "nra", ProductFieldValue.FromText("Custom")).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "include_cover_to_continue",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(products), database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();

        var recovered = new AppState(products);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        var benefit = Assert.IsType<SpouseLsdbCategory>(
            recovered.ActiveQuote.Benefit("Spouse - LSDB", category.Id));
        Assert.True(benefit.TryGetFieldValue("nra", out var nra));
        Assert.Equal(ProductFieldValue.FromText("Custom"), nra);
        Assert.True(benefit.IncludeCoverToContinue);
        await recovery.ReleaseAsync();
    }

    [Fact]
    public async Task LegacyConversionFieldsAreIgnoredAndCtrColumnsAreBlank()
    {
        var (state, products, _) = await CreateEditorAsync();
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("Spouse - LSDB", category.Id, true);
        var persistence = new StatePersistence(products);
        var root = System.Text.Json.Nodes.JsonNode.Parse(
            persistence.SaveStateJson(state))!.AsObject();
        var productCategory = root["payload"]!["quotes"]![0]!["product_categories"]!
            .AsArray()
            .Single(document =>
                document!["product_code"]!.GetValue<string>() == "Spouse - LSDB")!
            .AsObject();
        var fields = productCategory["fields"]!.AsArray();
        fields.Add(new System.Text.Json.Nodes.JsonObject
        {
            ["key"] = "include_conversion_option",
            ["kind"] = "boolean",
            ["boolean_value"] = true
        });
        fields.Add(new System.Text.Json.Nodes.JsonObject
        {
            ["key"] = "ctc_definition",
            ["kind"] = "text",
            ["text_value"] = "Own occupation"
        });

        var restored = persistence.LoadStateJson(root.ToJsonString());
        var restoredQuote = restored.ActiveQuote;
        var benefit = Assert.IsType<SpouseLsdbCategory>(
            restoredQuote.Benefit("Spouse - LSDB", category.Id));
        Assert.False(benefit.HasField("include_conversion_option"));
        Assert.False(benefit.HasField("ctc_definition"));
        Assert.DoesNotContain(products.Get("Spouse - LSDB")!.ValidateFields(benefit, 0),
            issue => issue.Field is "include_conversion_option" or "ctc_definition");

        var cells = CtrCatinputWriter.Write(restored, restoredQuote, products);
        var row = CtrCatinputLayout.CatRow0 + 1;
        Assert.Equal(string.Empty,
            cells[(row, RetiredFieldColumn("include_conversion_option"))]?.TextValue);
        Assert.Equal(string.Empty,
            cells[(row, RetiredFieldColumn("ctc_definition"))]?.TextValue);
    }

    private static int RetiredFieldColumn(string field) =>
        CtrFieldValues.BlockMap().Single(block =>
            block.Value.Code == "Spouse - LSDB"
            && CtrCatinputLayout.Row3.TryGetValue(block.Key, out var label)
            && CtrFieldValues.AttrFor(label) == field).Key;

    private static async Task<(AppState State, ProductRegistry Products, BenefitFieldEditor.SpouseLsdbEditor Editor)>
        CreateEditorAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        return (scope.ServiceProvider.GetRequiredService<AppState>(),
            scope.ServiceProvider.GetRequiredService<ProductRegistry>(),
            scope.ServiceProvider.GetRequiredService<BenefitFieldEditor.SpouseLsdbEditor>());
    }
}
