#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Benefits;

public sealed class AccidentalDisabilityEditorTests
{
    [Fact]
    public async Task ScopedEditorsBindFixedProductsAndPreserveAccidentalDeathDefaults()
    {
        var services = new ServiceCollection()
            .AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
        using var firstScope = provider.CreateScope();
        using var secondScope = provider.CreateScope();
        var state = firstScope.ServiceProvider.GetRequiredService<AppState>();
        var products = firstScope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("Accidental Death", category.Id, true);
        state.ActiveQuote.SetAllocated("Accidental Disability", category.Id, true);

        var death = firstScope.ServiceProvider.GetRequiredService<BenefitFieldEditor>();
        var disability = firstScope.ServiceProvider
            .GetRequiredService<BenefitFieldEditor.AccidentalDisabilityEditor>();
        var deathBenefit = Assert.IsType<AccidentalDeathCategory>(
            state.ActiveQuote.Benefit("Accidental Death", category.Id));
        var disabilityBenefit = Assert.IsType<AccidentalDisabilityCategory>(
            state.ActiveQuote.Benefit("Accidental Disability", category.Id));

        Assert.Equal([category], death.GetAllocatedCategories());
        Assert.Equal([category], disability.GetAllocatedCategories());
        Assert.Equal(50000000m, deathBenefit.MaximumCover);
        Assert.Equal(5000000m, disabilityBenefit.MaximumCover);
        Assert.Same(state, firstScope.ServiceProvider.GetRequiredService<AppState>());
        Assert.NotSame(state, secondScope.ServiceProvider.GetRequiredService<AppState>());
        Assert.NotSame(death, secondScope.ServiceProvider.GetRequiredService<BenefitFieldEditor>());
        Assert.NotSame(
            disability,
            secondScope.ServiceProvider
                .GetRequiredService<BenefitFieldEditor.AccidentalDisabilityEditor>());
        Assert.Same(products, firstScope.ServiceProvider.GetRequiredService<ProductRegistry>());
    }

    [Fact]
    public async Task FieldsUseAccidentalDisabilityMetadataDefaultsAndValidation()
    {
        var (state, editor, products) = await CreateEditorAsync();
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("Accidental Disability", category.Id, true);
        var product = products.Get("Accidental Disability")!;
        var fields = editor.GetFields(category.Id);
        var benefit = Assert.IsType<AccidentalDisabilityCategory>(
            state.ActiveQuote.Benefit("Accidental Disability", category.Id));

        Assert.Equal(["cover_type", "benefit_multiple", "maximum_cover"],
            fields.Select(field => field.Field.Key));
        Assert.Equal(product.Fields, fields.Select(field => field.Field));
        Assert.Equal(product.Fields[0].Choices, fields[0].Field.Choices);
        Assert.Equal("Cover type", fields[0].Field.Label);
        Assert.Equal("text", fields[0].Field.Kind);
        Assert.Equal("Multiple", benefit.CoverType);
        Assert.Equal(2m, benefit.BenefitMultiple);
        Assert.Equal(5000000m, benefit.MaximumCover);
        Assert.True(editor.TryEdit(category.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(3m)).Succeeded);
        Assert.Equal("Must be between 0 and 2.",
            Assert.Single(editor.GetValidationIssues(category.Id),
                issue => issue.Field == "benefit_multiple").Message);
        Assert.True(editor.TryEdit(category.Id, "maximum_cover",
            ProductFieldValue.FromNumber(6000000m)).Succeeded);
        Assert.Contains(editor.GetValidationIssues(category.Id),
            issue => issue.Field == "maximum_cover"
                && issue.Message == "Maximum cover must not exceed 5,000,000.");
    }

    [Fact]
    public async Task AllocationsAndValuesRefreshAcrossQuotesAndCategories()
    {
        var (state, editor, _) = await CreateEditorAsync();
        var first = state.AddCategory("First")!;
        var second = state.AddCategory("Second")!;
        var firstQuote = state.ActiveQuote;
        firstQuote.SetAllocated("Accidental Disability", first.Id, true);
        editor.TryEdit(first.Id, "maximum_cover", ProductFieldValue.FromNumber(100000m));
        firstQuote.SetAllocated("Accidental Disability", second.Id, true);
        editor.TryEdit(second.Id, "maximum_cover", ProductFieldValue.FromNumber(200000m));
        Assert.Equal([first, second], editor.GetAllocatedCategories());
        Assert.Equal(ProductFieldValue.FromNumber(100000m),
            Value(editor, first.Id, "maximum_cover"));
        Assert.Equal(ProductFieldValue.FromNumber(200000m),
            Value(editor, second.Id, "maximum_cover"));

        var secondQuote = state.AddQuote();
        secondQuote.SetAllocated("Accidental Disability", second.Id, true);
        editor.TryEdit(second.Id, "maximum_cover", ProductFieldValue.FromNumber(300000m));
        Assert.Equal([second], editor.GetAllocatedCategories());
        Assert.Equal(ProductFieldValue.FromNumber(300000m),
            Value(editor, second.Id, "maximum_cover"));
        state.SetActive(0);
        Assert.Equal([first, second], editor.GetAllocatedCategories());
        Assert.Equal(ProductFieldValue.FromNumber(100000m),
            Value(editor, first.Id, "maximum_cover"));
        Assert.Equal(ProductFieldValue.FromNumber(200000m),
            Value(editor, second.Id, "maximum_cover"));
    }

    [Fact]
    public async Task EditorReturnsAnExplicitlyEmptyAllocationSet()
    {
        var (state, editor, _) = await CreateEditorAsync();
        var category = state.AddCategory("Unallocated")!;

        Assert.Empty(editor.GetAllocatedCategories());
        Assert.Empty(editor.GetFields(category.Id));
        Assert.Empty(editor.GetValidationIssues(category.Id));
    }

    [Fact]
    public async Task RejectedWritesDoNotMutateAllocatedOrUnallocatedValues()
    {
        var (state, editor, _) = await CreateEditorAsync();
        var unallocated = state.AddCategory("Unallocated")!;
        var allocated = state.AddCategory("Allocated")!;
        state.ActiveQuote.SetAllocated("Accidental Disability", allocated.Id, true);
        var benefit = Assert.IsType<AccidentalDisabilityCategory>(
            state.ActiveQuote.Benefit("Accidental Disability", allocated.Id));
        var originalCover = benefit.CoverType;
        var originalMultiple = benefit.BenefitMultiple;
        var originalMaximum = benefit.MaximumCover;

        Assert.False(editor.TryEdit(unallocated.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(3m)).Succeeded);
        Assert.False(editor.TryEdit(allocated.Id, "unknown_field",
            ProductFieldValue.FromText("Changed")).Succeeded);
        Assert.False(editor.TryEdit(allocated.Id, "maximum_cover",
            ProductFieldValue.FromText("Changed")).Succeeded);
        Assert.Equal(originalCover, benefit.CoverType);
        Assert.Equal(originalMultiple, benefit.BenefitMultiple);
        Assert.Equal(originalMaximum, benefit.MaximumCover);
        editor.TryEdit(allocated.Id, "cover_type", ProductFieldValue.FromText("Age Bands"));
        Assert.False(editor.TryEdit(allocated.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(4m)).Succeeded);

        Assert.Equal("Age Bands", benefit.CoverType);
        Assert.Equal(originalMultiple, benefit.BenefitMultiple);
        Assert.Equal(originalMaximum, benefit.MaximumCover);
    }

    [Fact]
    public async Task MetadataGatingRetainsDisabledValueAndValidationDoesNotBlockDrafts()
    {
        var (state, editor, _) = await CreateEditorAsync();
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("Accidental Disability", category.Id, true);
        var benefit = Assert.IsType<AccidentalDisabilityCategory>(
            state.ActiveQuote.Benefit("Accidental Disability", category.Id));

        Assert.True(editor.TryEdit(category.Id, "cover_type",
            ProductFieldValue.FromText("Age Bands")).Succeeded);
        Assert.False(editor.GetFields(category.Id)
            .Single(field => field.Field.Key == "benefit_multiple").IsEnabled);
        Assert.False(editor.TryEdit(category.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(4m)).Succeeded);
        Assert.Equal(2m, benefit.BenefitMultiple);
        Assert.True(editor.TryEdit(category.Id, "cover_type",
            ProductFieldValue.FromText("Multiple")).Succeeded);
        Assert.True(editor.GetFields(category.Id)
            .Single(field => field.Field.Key == "benefit_multiple").IsEnabled);
        Assert.Equal(2m, benefit.BenefitMultiple);

        var invalid = editor.TryEdit(category.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(3m));
        Assert.True(invalid.Succeeded);
        Assert.Equal("Must be between 0 and 2.", Assert.Single(invalid.Issues).Message);
        Assert.Equal(3m, benefit.BenefitMultiple);
        var blank = editor.TryEdit(category.Id, "benefit_multiple", null);
        Assert.True(blank.Succeeded);
        Assert.Null(benefit.BenefitMultiple);
        Assert.Contains(editor.GetValidationIssues(category.Id),
            issue => issue.Field == "benefit_multiple");
    }

    [Fact]
    public async Task LockedAllocationEditsPreserveOtherProductQuoteAndTenderState()
    {
        var (state, editor, _) = await CreateEditorAsync();
        var category = state.AddCategory("Allocated")!;
        var otherCategory = state.AddCategory("Other")!;
        var firstQuote = state.ActiveQuote;
        var firstBenefit = AllocateDisability(firstQuote, category.Id);
        var otherBenefit = AllocateDisability(firstQuote, otherCategory.Id);
        firstQuote.SetLocked("Accidental Disability", category.Id, true);
        var deathBenefit = AllocateDeath(firstQuote, category.Id, 1.5m);
        firstQuote.SetLocked("Accidental Death", category.Id, true);
        firstQuote.SetScheme(new Scheme
        {
            Details = new SchemeDetails { SchemeName = "Original scheme" }
        });
        firstQuote.Members.SetSheetRows("Member Data",
            [new MemberRow { Name = "Original member", MemberId = "M-1" }]);
        firstQuote.PremiumRefund.LossesCarriedForward = string.Empty;
        firstQuote.PremiumRefund.Applies["Synthetic product"] = true;
        state.Summary["label"] = "Unchanged summary";

        var secondQuote = state.AddQuote();
        var secondBenefit = AllocateDisability(secondQuote, category.Id);
        secondBenefit.BenefitMultiple = 1.75m;
        secondQuote.SetLocked("Accidental Disability", category.Id, true);
        var secondDeath = AllocateDeath(secondQuote, category.Id, 2.25m);
        state.SetActive(0);

        Assert.True(editor.TryEdit(category.Id, "cover_type",
            ProductFieldValue.FromText("Age Bands")).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "maximum_cover",
            ProductFieldValue.FromNumber(1250000m)).Succeeded);
        Assert.True(firstQuote.IsAllocated("Accidental Disability", category.Id));
        Assert.True(firstQuote.IsLocked("Accidental Disability", category.Id));
        Assert.Equal("Age Bands", firstBenefit.CoverType);
        Assert.Equal(1250000m, firstBenefit.MaximumCover);
        Assert.Equal(2m, firstBenefit.BenefitMultiple);
        Assert.Equal(2m, otherBenefit.BenefitMultiple);
        Assert.Equal(1.5m, deathBenefit.BenefitMultiple);
        Assert.Equal(1.75m, secondBenefit.BenefitMultiple);
        Assert.Equal(2.25m, secondDeath.BenefitMultiple);
        Assert.True(secondQuote.IsAllocated("Accidental Disability", category.Id));
        Assert.True(secondQuote.IsLocked("Accidental Disability", category.Id));
        Assert.Equal("Original scheme", firstQuote.Scheme.Details.SchemeName);
        Assert.Equal("Original member",
            Assert.Single(firstQuote.Members.GetSheetRows("Member Data")).Name);
        Assert.Equal("Unchanged summary", state.Summary["label"]!.GetValue<string>());
        Assert.Equal(string.Empty, firstQuote.PremiumRefund.LossesCarriedForward);
        Assert.True(firstQuote.PremiumRefund.Applies["Synthetic product"]);
        Assert.Equal(2, state.Categories.Count);
    }

    [Fact]
    public async Task PendingDraftCanBeAbandonedAndFailedSaveCanBeRetried()
    {
        var (state, editor, _) = await CreateEditorAsync();
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("Accidental Disability", category.Id, true);
        var benefit = Assert.IsType<AccidentalDisabilityCategory>(
            state.ActiveQuote.Benefit("Accidental Disability", category.Id));
        var lifecycle = new BenefitFieldEditor.BenefitSaveLifecycle();
        lifecycle.SetPendingFieldCommit(true);
        var navigation = lifecycle.WaitForNavigationAsync();
        lifecycle.SetPendingFieldCommit(false);
        Assert.True(await navigation.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(2m, benefit.BenefitMultiple);

        await Assert.ThrowsAsync<IOException>(() => lifecycle.SaveAsync(
            _ => Task.FromException(new IOException("Synthetic save failure."))));
        Assert.False(await lifecycle.WaitForNavigationAsync());
        await lifecycle.SaveAsync(_ => Task.CompletedTask);
        Assert.True(await lifecycle.WaitForNavigationAsync());
        Assert.Equal(2m, Value(editor, category.Id, "benefit_multiple")!.Value.NumberValue);
        await lifecycle.DisposeAsync();
    }

    private static async Task<(AppState State, BenefitFieldEditor Editor, ProductRegistry Products)>
        CreateEditorAsync()
    {
        var services = new ServiceCollection();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        using var provider = services.BuildServiceProvider();
        var products = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(products);
        return (state,
            new BenefitFieldEditor.AccidentalDisabilityEditor(state, products),
            products);
    }

    private static ProductFieldValue? Value(
        BenefitFieldEditor editor,
        CategoryId categoryId,
        string fieldKey) =>
        editor.GetFields(categoryId)
            .Single(field => field.Field.Key == fieldKey).Value;

    private static AccidentalDisabilityCategory AllocateDisability(
        Quote quote,
        CategoryId categoryId)
    {
        quote.SetAllocated("Accidental Disability", categoryId, true);
        return Assert.IsType<AccidentalDisabilityCategory>(
            quote.Benefit("Accidental Disability", categoryId));
    }

    private static AccidentalDeathCategory AllocateDeath(
        Quote quote,
        CategoryId categoryId,
        decimal multiple)
    {
        quote.SetAllocated("Accidental Death", categoryId, true);
        var benefit = Assert.IsType<AccidentalDeathCategory>(
            quote.Benefit("Accidental Death", categoryId));
        benefit.BenefitMultiple = multiple;
        return benefit;
    }
}
