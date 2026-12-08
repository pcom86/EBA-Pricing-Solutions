#nullable enable

using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Import;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Schemes;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Progress;
using TenderTool.Web.Components.Benefits;

namespace TenderTool.Tests.Benefits;

public sealed class GlaEditorTests
{
    [Fact]
    public async Task ScopedEditorUsesFixedGlaMetadataAndOnlyAllocatedCategories()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditor.GlaEditor>();
        var products = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var product = products.Get("GLA")!;
        var category = state.AddCategory("Allocated")!;
        var unallocated = state.AddCategory("Unallocated")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);

        var fields = editor.GetFields(category.Id);
        Assert.Equal("Group Life Assurance", product.Name);
        Assert.Equal([category], editor.GetAllocatedCategories());
        Assert.Equal(product.Fields, fields.Select(field => field.Field));
        Assert.Equal(12, fields.Count);
        Assert.Equal(
            ["pensioner_category", "cover_type", "benefit_multiple", "cover_net_of_tax",
                "include_orb", "nra", "deferred_retirals", "deferred_retirement_age",
                "include_conversion_option", "conversion_option_structure",
                "include_cover_to_continue", "ctc_definition"],
            fields.Select(field => field.Field.Key));
        Assert.DoesNotContain(fields, field => field.Field.Key == "maximum_cover");
        Assert.Empty(editor.GetFields(unallocated.Id));
        Assert.Equal("Multiple", Field(editor, category.Id, "cover_type")!.Value.TextValue);
        Assert.Equal(3m, Field(editor, category.Id, "benefit_multiple")!.Value.NumberValue);
        Assert.Equal(65m, Field(editor, category.Id, "nra")!.Value.NumberValue);
        Assert.Equal(70, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);
        Assert.Equal("No", Field(editor, category.Id, "include_orb")!.Value.TextValue);
        Assert.Equal("Retirement and Withdrawal",
            Field(editor, category.Id, "conversion_option_structure")!.Value.TextValue);
        Assert.Equal("Other disability", Field(editor, category.Id, "ctc_definition")!.Value.TextValue);
        Assert.All(BooleanFieldKeys, key =>
        {
            Assert.Equal("bool", product.Fields.Single(field => field.Key == key).Kind);
            Assert.False(Field(editor, category.Id, key)!.Value.BooleanValue);
        });

        using var secondScope = provider.CreateScope();
        Assert.Empty(secondScope.ServiceProvider
            .GetRequiredService<BenefitFieldEditor.GlaEditor>().GetAllocatedCategories());
    }

    [Fact]
    public async Task RenderedGlaFieldsExcludeRetiredWaiverAndGenericMaximum()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditor.GlaEditor>();
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);
        using var services = new ServiceCollection().AddLogging()
            .AddScoped<TenderTool.Web.Validation.ValidationState>().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        var markup = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = new System.Text.StringBuilder();
            foreach (var (field, value, enabled) in editor.GetFields(category.Id))
            {
                var rendered = await renderer.RenderComponentAsync<BenefitField>(
                    ParameterView.FromDictionary(new Dictionary<string, object?>
                    {
                        [nameof(BenefitField.Field)] = field,
                        [nameof(BenefitField.Value)] = value,
                        [nameof(BenefitField.IsEnabled)] = enabled
                    }));
                result.Append(rendered.ToHtmlString());
            }
            return result.ToString();
        });

        Assert.Contains("Benefit multiple", markup);
        Assert.DoesNotContain("Include waiver", markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("maximum_cover", markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RetiredWaiverIsIgnoredOnRestoreAndBlankedInCtr()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var products = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditor.GlaEditor>();
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);
        var persistence = new StatePersistence(products);
        var root = System.Text.Json.Nodes.JsonNode.Parse(persistence.SaveStateJson(state))!.AsObject();
        var document = root["payload"]!["quotes"]![0]!["product_categories"]!.AsArray()
            .Single(item => item!["product_code"]!.GetValue<string>() == "GLA")!;
        document["fields"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject
        {
            ["key"] = "include_waiver",
            ["kind"] = "boolean",
            ["boolean_value"] = true
        });

        var restored = persistence.LoadStateJson(root.ToJsonString());
        var benefit = Assert.IsType<GlaCategory>(restored.ActiveQuote.Benefit("GLA", category.Id));
        Assert.False(benefit.HasField("include_waiver"));
        Assert.DoesNotContain(products.Get("GLA")!.ValidateFields(benefit, 0),
            issue => issue.Field == "include_waiver");
        Assert.DoesNotContain("include_waiver", persistence.SaveStateJson(restored));
        Assert.DoesNotContain(editor.GetFields(category.Id), field => field.Field.Key == "include_waiver");
        Assert.False(editor.TryEdit(category.Id, "include_waiver", ProductFieldValue.FromBoolean(true)).Succeeded);
        var cells = CtrCatinputWriter.Write(restored, restored.ActiveQuote, products);
        Assert.Equal("Include Waiver", CtrCatinputLayout.Row3[29]);
        Assert.Equal(string.Empty, cells[(CtrCatinputLayout.CatRow0 + 1, 29)]?.TextValue);
    }

    [Fact]
    public async Task GlaFieldChoicesMatchRegisteredReferenceMetadata()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var fields = scope.ServiceProvider.GetRequiredService<ProductRegistry>()
            .Get("GLA")!.Fields;

        Assert.Equal(
            ["Multiple", "Age Bands(Cover in Member data)", "Cover in member data"],
            fields.Single(field => field.Key == "cover_type").Choices);
        Assert.Equal(
            ["No", "ORB", "ORB Lite", "Simple ORB", "Simple ORB Lite"],
            fields.Single(field => field.Key == "include_orb").Choices);
        Assert.Equal(
            Enumerable.Range(55, 11).Select(value => value.ToString()).Append("Custom"),
            fields.Single(field => field.Key == "nra").Choices);
        Assert.Equal(
            Enumerable.Range(60, 40).Select(value => value.ToString()),
            fields.Single(field => field.Key == "deferred_retirement_age").Choices);
        Assert.Equal(
            ["Retirement and Withdrawal", "Withdrawal only"],
            fields.Single(field => field.Key == "conversion_option_structure").Choices);
        Assert.Equal(
            ["Synergy 1 yr payout", "Synergy 2 yr payout", "Other disability"],
            fields.Single(field => field.Key == "ctc_definition").Choices);
        Assert.Equal("Custom", fields.Single(field => field.Key == "nra").Choices!.Last());
        Assert.True(fields.Single(field => field.Key == "nra").Editable);
    }

    [Fact]
    public async Task GlaBooleanFieldsUseTypedValuesAndKeepQuoteCategoryIsolation()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditor.GlaEditor>();
        var firstCategory = state.AddCategory("Alpha")!;
        var secondCategory = state.AddCategory("Beta")!;
        var firstQuote = state.ActiveQuote;
        firstQuote.SetAllocated("GLA", firstCategory.Id, true);
        firstQuote.SetLocked("GLA", firstCategory.Id, true);
        Assert.True(editor.TryEdit(firstCategory.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(4.5m)).Succeeded);

        var secondQuote = state.AddQuote();
        secondQuote.SetAllocated("GLA", secondCategory.Id, true);
        Assert.True(editor.TryEdit(secondCategory.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(6.5m)).Succeeded);
        Assert.Equal([secondCategory], editor.GetAllocatedCategories());
        Assert.False(editor.TryEdit(firstCategory.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(8m)).Succeeded);

        state.SetActive(0);
        Assert.Equal([firstCategory], editor.GetAllocatedCategories());
        foreach (var key in BooleanFieldKeys)
        {
            Assert.True(editor.TryEdit(firstCategory.Id, key,
                ProductFieldValue.FromBoolean(true)).Succeeded);
            Assert.Equal(ProductFieldValueKind.Boolean,
                Field(editor, firstCategory.Id, key)!.Value.Kind);
            Assert.True(editor.TryEdit(firstCategory.Id, key,
                ProductFieldValue.FromBoolean(false)).Succeeded);
            Assert.False(Field(editor, firstCategory.Id, key)!.Value.BooleanValue);
        }

        Assert.True(editor.TryEdit(firstCategory.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(5m)).Succeeded);
        Assert.Equal(5m, Field(editor, firstCategory.Id, "benefit_multiple")!.Value.NumberValue);
        state.SetActive(1);
        Assert.Equal(6.5m, Field(editor, secondCategory.Id, "benefit_multiple")!.Value.NumberValue);
        state.SetActive(0);
        Assert.True(firstQuote.IsLocked("GLA", firstCategory.Id));
        Assert.True(firstQuote.IsAllocated("GLA", firstCategory.Id));
    }

    [Fact]
    public async Task GlaGatesRetainDisabledValuesAndCtcUsesConversionFlag()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditor.GlaEditor>();
        var category = state.AddCategory("Alpha")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);

        Assert.True(editor.TryEdit(category.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(4.5m)).Succeeded);
        foreach (var cover in CoverTypeChoices.Skip(1))
        {
            Assert.True(editor.TryEdit(category.Id, "cover_type", ProductFieldValue.FromText(cover)).Succeeded);
            Assert.False(Enabled(editor, category.Id, "benefit_multiple"));
            Assert.False(editor.TryEdit(category.Id, "benefit_multiple",
                ProductFieldValue.FromNumber(8m)).Succeeded);
            Assert.Equal(4.5m, Field(editor, category.Id, "benefit_multiple")!.Value.NumberValue);
        }
        Assert.True(editor.TryEdit(category.Id, "cover_type", ProductFieldValue.FromText("Multiple")).Succeeded);
        Assert.True(Enabled(editor, category.Id, "benefit_multiple"));

        Assert.True(editor.TryEdit(category.Id, "deferred_retirals",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(75)).Succeeded);
        Assert.True(Enabled(editor, category.Id, "deferred_retirement_age"));
        Assert.True(editor.TryEdit(category.Id, "deferred_retirals",
            ProductFieldValue.FromBoolean(false)).Succeeded);
        Assert.False(Enabled(editor, category.Id, "deferred_retirement_age"));
        Assert.False(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(80)).Succeeded);
        Assert.Equal(75, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);

        Assert.True(editor.TryEdit(category.Id, "include_conversion_option",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "conversion_option_structure",
            ProductFieldValue.FromText("Withdrawal only")).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "ctc_definition",
            ProductFieldValue.FromText("Synergy 1 yr payout")).Succeeded);
        Assert.True(Enabled(editor, category.Id, "conversion_option_structure"));
        Assert.True(Enabled(editor, category.Id, "ctc_definition"));
        Assert.True(editor.TryEdit(category.Id, "include_cover_to_continue",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(Enabled(editor, category.Id, "ctc_definition"));
        Assert.True(editor.TryEdit(category.Id, "include_conversion_option",
            ProductFieldValue.FromBoolean(false)).Succeeded);
        Assert.False(Enabled(editor, category.Id, "ctc_definition"));
        Assert.False(editor.TryEdit(category.Id, "ctc_definition",
            ProductFieldValue.FromText("Other disability")).Succeeded);
        Assert.Equal("Withdrawal only", Field(editor, category.Id, "conversion_option_structure")!.Value.TextValue);
        Assert.Equal("Synergy 1 yr payout", Field(editor, category.Id, "ctc_definition")!.Value.TextValue);
    }

    [Fact]
    public async Task GlaNraSupportsFractionsAndStillRejectsOutOfRangeValues()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditor.GlaEditor>();
        var category = state.AddCategory("Allocated")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);

        Assert.False(Enabled(editor, category.Id, "deferred_retirement_age"));
        Assert.False(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(60)).Succeeded);
        Assert.Equal(70, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);

        Assert.True(editor.TryEdit(category.Id, "deferred_retirals",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        var unsupportedAge = editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(59));
        Assert.False(unsupportedAge.Succeeded);
        Assert.Equal(70, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);
        Assert.False(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromNumber(60m)).Succeeded);
        Assert.Equal(70, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);

        for (var nra = 55; nra <= 65; nra++)
        {
            Assert.True(editor.TryEdit(category.Id, "nra",
                ProductFieldValue.FromNumber(nra)).Succeeded);
            Assert.Equal(nra, Field(editor, category.Id, "nra")!.Value.NumberValue);
        }

        Assert.True(editor.TryEdit(category.Id, "nra",
            ProductFieldValue.FromNumber(62.5m)).Succeeded);
        Assert.Equal(62.5m, Field(editor, category.Id, "nra")!.Value.NumberValue);
        Assert.True(editor.TryEdit(category.Id, "nra",
            ProductFieldValue.FromText("Custom")).Succeeded);
        Assert.Equal(ProductFieldValueKind.Text, Field(editor, category.Id, "nra")!.Value.Kind);
        var unsupportedNra = editor.TryEdit(category.Id, "nra",
            ProductFieldValue.FromNumber(54m));
        Assert.True(unsupportedNra.Succeeded);
        Assert.Contains(unsupportedNra.Issues, issue => issue.Field == "nra");
        Assert.Equal(54m, Field(editor, category.Id, "nra")!.Value.NumberValue);

        Assert.True(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(60)).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(99)).Succeeded);
        var unsupportedUpperAge = editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(100));
        Assert.False(unsupportedUpperAge.Succeeded);
        Assert.Equal(99, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);

        Assert.True(editor.TryEdit(category.Id, "deferred_retirals",
            ProductFieldValue.FromBoolean(false)).Succeeded);
        Assert.False(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(60)).Succeeded);
        Assert.Equal(99, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);
    }

    [Fact]
    public async Task GlaRejectsUnsupportedChoicesAndWrongTypesWithoutMutation()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditor.GlaEditor>();
        var allocated = state.AddCategory("Allocated")!;
        var unallocated = state.AddCategory("Unallocated")!;
        state.ActiveQuote.SetAllocated("GLA", allocated.Id, true);

        foreach (var key in FixedChoiceFieldKeys)
            Assert.False(editor.TryEdit(allocated.Id, key, ProductFieldValue.FromText("Unknown")).Succeeded);
        Assert.False(editor.TryEdit(allocated.Id, "benefit_multiple",
            ProductFieldValue.FromText("3")).Succeeded);
        Assert.False(editor.TryEdit(allocated.Id, "pensioner_category",
            ProductFieldValue.FromText("true")).Succeeded);
        Assert.False(editor.TryEdit(allocated.Id, "unknown_field",
            ProductFieldValue.FromText("value")).Succeeded);
        Assert.False(editor.TryEdit(unallocated.Id, "cover_type",
            ProductFieldValue.FromText("Multiple")).Succeeded);
        Assert.Equal("Multiple", Field(editor, allocated.Id, "cover_type")!.Value.TextValue);
        Assert.Equal(3m, Field(editor, allocated.Id, "benefit_multiple")!.Value.NumberValue);
    }

    [Fact]
    public async Task GlaKeepsRangeInvalidNumbersWithIssuesAndRetainsCustomNraAsText()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditor.GlaEditor>();
        var category = state.AddCategory("Allocated")!;
        state.ActiveQuote.SetAllocated("GLA", category.Id, true);

        var maximumMultiple = editor.TryEdit(category.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(10m));
        Assert.True(maximumMultiple.Succeeded);
        Assert.Empty(maximumMultiple.Issues);
        var multiple = editor.TryEdit(category.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(11m));
        Assert.True(multiple.Succeeded);
        Assert.Contains(multiple.Issues, issue => issue.Field == "benefit_multiple");
        Assert.Equal(11m, Field(editor, category.Id, "benefit_multiple")!.Value.NumberValue);
        var zeroMultiple = editor.TryEdit(category.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(0m));
        Assert.True(zeroMultiple.Succeeded);
        Assert.Contains(zeroMultiple.Issues, issue => issue.Field == "benefit_multiple");
        Assert.False(editor.TryEdit(category.Id, "nra",
            ProductFieldValue.FromInteger(54)).Succeeded);
        Assert.Equal(65m, Field(editor, category.Id, "nra")!.Value.NumberValue);
        Assert.True(editor.TryEdit(category.Id, "nra", ProductFieldValue.FromNumber(65m)).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "deferred_retirals",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        var belowNra = editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(64));
        Assert.True(belowNra.Succeeded);
        Assert.Contains(belowNra.Issues, issue => issue.Field == "deferred_retirement_age");
        Assert.False(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(100)).Succeeded);
        Assert.Equal(64, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);
        Assert.True(editor.TryEdit(category.Id, "nra", ProductFieldValue.FromText("Custom")).Succeeded);
        Assert.Equal(ProductFieldValueKind.Text, Field(editor, category.Id, "nra")!.Value.Kind);
        Assert.Equal("Custom", Field(editor, category.Id, "nra")!.Value.TextValue);
        Assert.True(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(60)).Succeeded);
    }

    [Fact]
    public async Task SqliteRecoveryPreservesGlaQuotesDisabledValuesAndUnrelatedState()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var products = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditor.GlaEditor>();
        var alpha = state.AddCategory("Alpha")!;
        state.ActiveQuote.SetAllocated("GLA", alpha.Id, true);
        state.ActiveQuote.SetLocked("GLA", alpha.Id, true);
        state.ActiveQuote.SetAllocated("Accidental Death", alpha.Id, true);
        var defaultEditor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditor>();
        Assert.True(defaultEditor.TryEdit(alpha.Id, "maximum_cover",
            ProductFieldValue.FromNumber(250000m)).Succeeded);
        state.ActiveQuote.Benefits.SetBenefitDetail("GLA", alpha.Id,
            new OrbProductDetail { BenefitStructure = "Separate synthetic detail" });
        state.ActiveQuote.SetScheme(new Scheme { Details = new SchemeDetails { SchemeName = "Synthetic scheme" } });
        state.ActiveQuote.PremiumRefund.LossesCarriedForward = "Synthetic premium refund";
        state.Summary["fixture"] = "synthetic";
        SetStoredGlaValues(editor, alpha.Id);
        await EnterNumericDraftAsync(editor, alpha.Id, "nra", "62.5");

        var beta = state.AddCategory("Beta")!;
        var secondQuote = state.AddQuote();
        secondQuote.SetAllocated("GLA", beta.Id, true);
        Assert.True(editor.TryEdit(beta.Id, "cover_type", ProductFieldValue.FromText("Multiple")).Succeeded);
        await EnterNumericDraftAsync(editor, beta.Id, "benefit_multiple", "1.256");
        Assert.True(editor.TryEdit(beta.Id, "pensioner_category", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(beta.Id, "nra", ProductFieldValue.FromText("Custom")).Succeeded);
        state.SetActive(1);

        await using var database = await AutosaveTestDatabase.CreateAsync();
        var sqlite = new SqliteAutosaveRepository(
            database, new StatePersistence(products), database.Options, database.Clock);
        var repository = new ProgressFileTestRepository(sqlite);
        var autosave = new LocalAutosaveSession(state, repository);
        await autosave.SaveAsync();
        var saved = autosave.Current!;
        await autosave.ReleaseAsync();
        var recovered = new AppState(products);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);

        Assert.Equal(1, recovered.ActiveIndex);
        Assert.Equal("synthetic", recovered.Summary["fixture"]?.GetValue<string>());
        Assert.Equal("Synthetic scheme", recovered.Quotes[0].Scheme.Details.SchemeName);
        Assert.Equal("Synthetic premium refund", recovered.Quotes[0].PremiumRefund.LossesCarriedForward);
        Assert.True(recovered.Quotes[0].IsLocked("GLA", alpha.Id));
        Assert.Equal(250000m, Assert.IsType<AccidentalDeathCategory>(
            recovered.Quotes[0].Benefit("Accidental Death", alpha.Id)).MaximumCover);
        Assert.Equal("Separate synthetic detail",
            Assert.IsType<OrbProductDetail>(
                recovered.Quotes[0].Benefits.GetBenefitDetail("GLA", alpha.Id)).BenefitStructure);
        var first = Assert.IsType<GlaCategory>(recovered.Quotes[0].Benefit("GLA", alpha.Id));
        var second = Assert.IsType<GlaCategory>(recovered.Quotes[1].Benefit("GLA", beta.Id));
        Assert.Equal("Cover in member data", first.CoverType);
        Assert.Equal(4.5m, first.BenefitMultiple);
        Assert.False(first.DeferredRetirals);
        Assert.Equal(75, first.DeferredRetirementAge);
        Assert.False(first.IncludeConversionOption);
        Assert.Equal("Withdrawal only", first.ConversionOptionStructure);
        Assert.Equal("Synergy 1 yr payout", first.CtcDefinition);
        Assert.Equal(62.5m, first.Nra);
        Assert.True(second.PensionerCategory);
        Assert.Equal(1.256m, second.BenefitMultiple);
        Assert.Equal("Custom", second.NraText);
        var firstCtr = CtrCatinputWriter.Write(recovered, recovered.Quotes[0], products);
        var secondCtr = CtrCatinputWriter.Write(recovered, recovered.Quotes[1], products);
        Assert.Equal(62.5m, CtrNumber(firstCtr, "GLA", "nra", CtrCatinputLayout.CatRow0 + 1));
        Assert.Equal(1.256m, CtrNumber(secondCtr, "GLA", "benefit_multiple", CtrCatinputLayout.CatRow0 + 2));
        await recovery.ReleaseAsync();
    }

    [Fact]
    public async Task PendingUnblurredNumericDraftWaitsForSaveAndCommitsOnce()
    {
        await using var fixture = await PendingCommitFixture.CreateAsync();
        var commitCount = 0;
        var saveStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completeSave = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Lifecycle.SetPendingFieldCommit(true);
        var navigation = fixture.Lifecycle.WaitForNavigationAsync(async () =>
        {
            commitCount++;
            try
            {
                Assert.True(fixture.Editor.TryEdit(fixture.Category.Id, "benefit_multiple",
                    ProductFieldValue.FromNumber(4.5m)).Succeeded);
                await fixture.Lifecycle.SaveAsync(async token =>
                {
                    saveStarted.TrySetResult();
                    await completeSave.Task;
                    await fixture.Autosave.SaveAsync(token);
                });
                return true;
            }
            finally { fixture.Lifecycle.SetPendingFieldCommit(false); }
        });

        await saveStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(navigation.IsCompleted);
        completeSave.TrySetResult();
        Assert.True(await navigation.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, commitCount);
        Assert.Equal(4.5m, fixture.Benefit.BenefitMultiple);
        var recovered = await fixture.RecoverAsync();
        Assert.Equal(4.5m, Assert.IsType<GlaCategory>(
            recovered.ActiveQuote.Benefit("GLA", fixture.Category.Id)).BenefitMultiple);
    }

    [Fact]
    public async Task PendingNraCustomTextCommitsAndPersistsBeforeNavigation()
    {
        await using var fixture = await PendingCommitFixture.CreateAsync();
        var commits = 0;
        fixture.Lifecycle.SetPendingFieldCommit(true);
        var navigation = await fixture.Lifecycle.WaitForNavigationAsync(async () =>
        {
            commits++;
            try
            {
                var edit = fixture.Editor.TryEdit(fixture.Category.Id, "nra",
                    ProductFieldValue.FromText("Custom"));
                if (!edit.Succeeded) return false;
                await fixture.Lifecycle.SaveAsync(_ => fixture.Autosave.SaveAsync());
                return true;
            }
            finally { fixture.Lifecycle.SetPendingFieldCommit(false); }
        });

        Assert.True(navigation);
        Assert.Equal(1, commits);
        Assert.Equal("Custom", fixture.Benefit.NraText);
        var recovered = await fixture.RecoverAsync();
        Assert.Equal("Custom", Assert.IsType<GlaCategory>(
            recovered.ActiveQuote.Benefit("GLA", fixture.Category.Id)).NraText);
        Assert.True(await fixture.Lifecycle.WaitForNavigationAsync());
        Assert.Equal(1, commits);
    }

    [Fact]
    public async Task InvalidPendingChoiceBlocksNavigationWithoutMutatingBenefit()
    {
        await using var fixture = await PendingCommitFixture.CreateAsync();
        var original = fixture.Benefit.CoverType;
        var draft = ProductFieldValue.FromText("Invalid choice");
        fixture.Lifecycle.SetPendingFieldCommit(true);
        var invalid = await fixture.Lifecycle.WaitForNavigationAsync(() =>
        {
            var edit = fixture.Editor.TryEdit(fixture.Category.Id, "cover_type", draft);
            fixture.Lifecycle.SetPendingFieldCommit(false);
            return Task.FromResult(edit.Succeeded);
        });
        Assert.False(invalid);
        Assert.Equal(original, fixture.Benefit.CoverType);
        Assert.Equal("Invalid choice", draft.TextValue);
    }

    [Fact]
    public async Task FailedPendingSaveBlocksNavigationUntilRetryWithoutReapplyingDraft()
    {
        await using var fixture = await PendingCommitFixture.CreateAsync();
        fixture.Repository.RejectWrites = true;
        var commits = 0;
        fixture.Lifecycle.SetPendingFieldCommit(true);
        var failed = await fixture.Lifecycle.WaitForNavigationAsync(async () =>
        {
            commits++;
            try
            {
                Assert.True(fixture.Editor.TryEdit(fixture.Category.Id, "benefit_multiple",
                    ProductFieldValue.FromNumber(5m)).Succeeded);
                await fixture.Lifecycle.SaveAsync(_ => fixture.Autosave.SaveAsync());
                return true;
            }
            catch (AutosaveException) { return true; }
            finally { fixture.Lifecycle.SetPendingFieldCommit(false); }
        });
        Assert.False(failed);
        fixture.Repository.RejectWrites = false;
        await fixture.Lifecycle.SaveAsync(_ => fixture.Autosave.SaveAsync());
        Assert.True(await fixture.Lifecycle.WaitForNavigationAsync());
        Assert.True(await fixture.Lifecycle.WaitForNavigationAsync());
        Assert.Equal(1, commits);
        Assert.Equal(5m, fixture.Benefit.BenefitMultiple);
        var recovered = await fixture.RecoverAsync();
        Assert.Equal(5m, Assert.IsType<GlaCategory>(
            recovered.ActiveQuote.Benefit("GLA", fixture.Category.Id)).BenefitMultiple);
    }

    private static readonly string[] BooleanFieldKeys =
    [
        "pensioner_category", "cover_net_of_tax", "deferred_retirals",
        "include_conversion_option", "include_cover_to_continue"
    ];

    private static readonly string[] FixedChoiceFieldKeys =
    [
        "cover_type", "include_orb", "conversion_option_structure", "ctc_definition"
    ];

    private static readonly string[] CoverTypeChoices =
    [
        "Multiple", "Age Bands(Cover in Member data)", "Cover in member data"
    ];

    private static ProductFieldValue? Field(
        BenefitFieldEditor.GlaEditor editor,
        CategoryId categoryId,
        string key) =>
        editor.GetFields(categoryId).Single(field => field.Field.Key == key).Value;

    private static bool Enabled(
        BenefitFieldEditor.GlaEditor editor,
        CategoryId categoryId,
        string key) =>
        editor.GetFields(categoryId).Single(field => field.Field.Key == key).IsEnabled;

    private static decimal? CtrNumber(
        IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> cells,
        string code,
        string field,
        int row)
    {
        var column = CtrFieldValues.BlockMap().Single(block =>
            block.Value.Code == code
            && CtrCatinputLayout.Row3.TryGetValue(block.Key, out var label)
            && CtrFieldValues.AttrFor(label) == field).Key;
        var value = cells[(row, column)];
        return value?.NumberValue
            ?? (value?.IntegerValue is { } integer ? (decimal)integer : null);
    }

    private static async Task EnterNumericDraftAsync(
        BenefitFieldEditor.GlaEditor editor,
        CategoryId categoryId,
        string fieldKey,
        string input)
    {
        var entry = editor.GetFields(categoryId)
            .Single(field => field.Field.Key == fieldKey);
        var receiver = new object();
        var editSucceeded = false;
        Func<Task>? pendingCommit = null;
        var component = new BenefitField();
        ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(BenefitField.Field)] = entry.Field,
            [nameof(BenefitField.Value)] = entry.Value,
            [nameof(BenefitField.IsEnabled)] = entry.IsEnabled,
            [nameof(BenefitField.Changed)] = EventCallback.Factory.Create<ProductFieldValue?>(
                receiver,
                value => editSucceeded = editor.TryEdit(categoryId, fieldKey, value).Succeeded),
            [nameof(BenefitField.CommitPendingChanged)] =
                EventCallback.Factory.Create<Func<Task>?>(receiver, commit => pendingCommit = commit)
        }).SetParameterProperties(component);

        await InvokeBenefitFieldMethodAsync(
            component,
            "TrackNumberDraftAsync",
            new ChangeEventArgs { Value = input });
        Assert.NotNull(pendingCommit);
        await pendingCommit!();
        Assert.True(editSucceeded);
    }

    private static Task InvokeBenefitFieldMethodAsync(
        BenefitField component,
        string methodName,
        params object?[] arguments) =>
        (Task)typeof(BenefitField).GetMethod(
            methodName,
            BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(component, arguments)!;

    private static void SetStoredGlaValues(
        BenefitFieldEditor.GlaEditor editor,
        CategoryId categoryId)
    {
        Assert.True(editor.TryEdit(categoryId, "cover_type",
            ProductFieldValue.FromText("Multiple")).Succeeded);
        Assert.True(editor.TryEdit(categoryId, "benefit_multiple",
            ProductFieldValue.FromNumber(4.5m)).Succeeded);
        Assert.True(editor.TryEdit(categoryId, "cover_type",
            ProductFieldValue.FromText("Cover in member data")).Succeeded);
        Assert.True(editor.TryEdit(categoryId, "deferred_retirals",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(categoryId, "deferred_retirement_age",
            ProductFieldValue.FromInteger(75)).Succeeded);
        Assert.True(editor.TryEdit(categoryId, "deferred_retirals",
            ProductFieldValue.FromBoolean(false)).Succeeded);
        Assert.True(editor.TryEdit(categoryId, "include_conversion_option",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(categoryId, "conversion_option_structure",
            ProductFieldValue.FromText("Withdrawal only")).Succeeded);
        Assert.True(editor.TryEdit(categoryId, "ctc_definition",
            ProductFieldValue.FromText("Synergy 1 yr payout")).Succeeded);
        Assert.True(editor.TryEdit(categoryId, "include_conversion_option",
            ProductFieldValue.FromBoolean(false)).Succeeded);
    }

    private static async Task<ServiceProvider> CreateProviderAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        return services.BuildServiceProvider(validateScopes: true);
    }

    private sealed class PendingCommitFixture : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly IServiceScope _scope;
        private readonly AutosaveTestDatabase _database;

        private PendingCommitFixture(
            ServiceProvider provider,
            IServiceScope scope,
            AutosaveTestDatabase database,
            AppState state,
            BenefitFieldEditor.GlaEditor editor,
            Category category,
            ProgressFileTestRepository repository,
            LocalAutosaveSession autosave)
        {
            _provider = provider;
            _scope = scope;
            _database = database;
            State = state;
            Editor = editor;
            Category = category;
            Repository = repository;
            Autosave = autosave;
            Lifecycle = new BenefitFieldEditor.BenefitSaveLifecycle();
        }

        public AppState State { get; }
        public BenefitFieldEditor.GlaEditor Editor { get; }
        public Category Category { get; }
        public ProgressFileTestRepository Repository { get; }
        public LocalAutosaveSession Autosave { get; }
        public BenefitFieldEditor.BenefitSaveLifecycle Lifecycle { get; }
        public GlaCategory Benefit => Assert.IsType<GlaCategory>(
            State.ActiveQuote.Benefit("GLA", Category.Id));

        public static async Task<PendingCommitFixture> CreateAsync()
        {
            var provider = await CreateProviderAsync();
            var scope = provider.CreateScope();
            var services = scope.ServiceProvider;
            var state = services.GetRequiredService<AppState>();
            var editor = services.GetRequiredService<BenefitFieldEditor.GlaEditor>();
            var category = state.AddCategory("Pending commit")!;
            state.ActiveQuote.SetAllocated("GLA", category.Id, true);
            var database = await AutosaveTestDatabase.CreateAsync();
            var products = services.GetRequiredService<ProductRegistry>();
            var repository = new ProgressFileTestRepository(new SqliteAutosaveRepository(
                database, new StatePersistence(products), database.Options, database.Clock));
            var autosave = new LocalAutosaveSession(state, repository);
            await autosave.SaveAsync();
            return new PendingCommitFixture(
                provider, scope, database, state, editor, category, repository, autosave);
        }

        public async Task<AppState> RecoverAsync()
        {
            var saved = Autosave.Current!;
            await Autosave.ReleaseAsync();
            var recovered = new AppState(_provider.GetRequiredService<ProductRegistry>());
            var recovery = new LocalAutosaveSession(recovered, Repository);
            await recovery.RecoverAsync(saved);
            await recovery.ReleaseAsync();
            return recovered;
        }

        public async ValueTask DisposeAsync()
        {
            await Lifecycle.DisposeAsync();
            await Autosave.ReleaseAsync();
            await _database.DisposeAsync();
            _scope.Dispose();
            _provider.Dispose();
        }
    }
}
