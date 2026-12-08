#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Benefits;

public sealed class DismembermentEditorTests
{
    [Fact]
    public async Task ScopedEditorUsesDismembermentMetadataAndValidation()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var products = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditor.DismembermentEditor>();
        var category = state.AddCategory("Synthetic")!;
        Assert.Empty(editor.GetAllocatedCategories());
        Assert.Empty(editor.GetFields(category.Id));

        state.ActiveQuote.SetAllocated("Dismemberment", category.Id, true);
        var product = products.Get("Dismemberment")!;
        var benefit = Assert.IsType<DismembermentCategory>(
            state.ActiveQuote.Benefit("Dismemberment", category.Id));
        var fields = editor.GetFields(category.Id);
        Assert.Equal([category], editor.GetAllocatedCategories());
        Assert.Equal(product.Fields, fields.Select(field => field.Field));
        Assert.Equal(["cover_type", "benefit_multiple", "maximum_cover"],
            fields.Select(field => field.Field.Key));
        Assert.Equal(2m, benefit.BenefitMultiple);
        Assert.Equal(5000000m, benefit.MaximumCover);

        var result = editor.TryEdit(category.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(100m));
        Assert.True(result.Succeeded);
        Assert.Equal(product.ValidateFields(benefit, category.Id.Value), result.Issues);
        Assert.Contains(result.Issues, issue => issue.Field == "benefit_multiple");
    }

    [Fact]
    public async Task RejectedWritesAndDisabledFieldsPreserveValues()
    {
        var (state, editor) = await CreateEditorAsync();
        var allocated = state.AddCategory("Allocated")!;
        var unallocated = state.AddCategory("Unallocated")!;
        state.ActiveQuote.SetAllocated("Dismemberment", allocated.Id, true);
        var benefit = Assert.IsType<DismembermentCategory>(
            state.ActiveQuote.Benefit("Dismemberment", allocated.Id));

        Assert.False(editor.TryEdit(unallocated.Id, "maximum_cover",
            ProductFieldValue.FromNumber(1m)).Succeeded);
        Assert.False(editor.TryEdit(allocated.Id, "cover_type",
            ProductFieldValue.FromText("unsupported")).Succeeded);
        Assert.False(editor.TryEdit(allocated.Id, "maximum_cover",
            ProductFieldValue.FromText("wrong type")).Succeeded);
        Assert.False(editor.TryEdit(allocated.Id, "missing",
            ProductFieldValue.FromNumber(1m)).Succeeded);
        Assert.Equal("Multiple", benefit.CoverType);
        Assert.Equal(5000000m, benefit.MaximumCover);

        Assert.True(editor.TryEdit(allocated.Id, "cover_type",
            ProductFieldValue.FromText("Cover in member data")).Succeeded);
        Assert.False(editor.GetFields(allocated.Id)
            .Single(field => field.Field.Key == "benefit_multiple").IsEnabled);
        Assert.False(editor.TryEdit(allocated.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(3m)).Succeeded);
        Assert.Equal(2m, benefit.BenefitMultiple);
        Assert.True(editor.TryEdit(allocated.Id, "cover_type",
            ProductFieldValue.FromText("Multiple")).Succeeded);
        Assert.True(editor.GetFields(allocated.Id)
            .Single(field => field.Field.Key == "benefit_multiple").IsEnabled);
        Assert.Equal(2m, benefit.BenefitMultiple);
    }

    [Fact]
    public async Task EditsAreIsolatedByQuoteCategoryAndProduct()
    {
        var (state, editor) = await CreateEditorAsync();
        var first = state.AddCategory("First")!;
        var second = state.AddCategory("Second")!;
        var firstQuote = state.ActiveQuote;
        firstQuote.SetAllocated("Dismemberment", first.Id, true);
        firstQuote.SetAllocated("Dismemberment", second.Id, true);
        firstQuote.SetAllocated("Accidental Death", first.Id, true);
        firstQuote.SetLocked("Dismemberment", first.Id, true);
        var otherProduct = Assert.IsType<AccidentalDeathCategory>(
            firstQuote.Benefit("Accidental Death", first.Id));
        var originalOtherProduct = otherProduct.MaximumCover;
        var secondQuote = state.AddQuote();
        secondQuote.SetAllocated("Dismemberment", first.Id, true);
        state.SetActive(0);

        Assert.True(editor.TryEdit(first.Id, "maximum_cover",
            ProductFieldValue.FromNumber(123m)).Succeeded);
        Assert.Equal(123m, Assert.IsType<DismembermentCategory>(
            firstQuote.Benefit("Dismemberment", first.Id)).MaximumCover);
        Assert.Equal(5000000m, Assert.IsType<DismembermentCategory>(
            firstQuote.Benefit("Dismemberment", second.Id)).MaximumCover);
        Assert.Equal(originalOtherProduct, otherProduct.MaximumCover);
        Assert.True(firstQuote.IsLocked("Dismemberment", first.Id));
        state.SetActive(1);
        Assert.Equal([first], editor.GetAllocatedCategories());
        Assert.Equal(5000000m, Assert.IsType<DismembermentCategory>(
            secondQuote.Benefit("Dismemberment", first.Id)).MaximumCover);
    }

    [Fact]
    public async Task AbandonedDraftAndFailedSaveDoNotAllowUnsafeNavigation()
    {
        var (state, editor) = await CreateEditorAsync();
        var category = state.AddCategory("Synthetic")!;
        state.ActiveQuote.SetAllocated("Dismemberment", category.Id, true);
        var benefit = Assert.IsType<DismembermentCategory>(
            state.ActiveQuote.Benefit("Dismemberment", category.Id));
        await using var lifecycle = new BenefitFieldEditor.BenefitSaveLifecycle();

        lifecycle.SetPendingFieldCommit(true);
        var navigation = lifecycle.WaitForNavigationAsync();
        Assert.False(navigation.IsCompleted);
        lifecycle.SetPendingFieldCommit(false);
        Assert.True(await navigation.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(5000000m, benefit.MaximumCover);

        Assert.True(editor.TryEdit(category.Id, "maximum_cover",
            ProductFieldValue.FromNumber(123m)).Succeeded);
        await Assert.ThrowsAsync<IOException>(() => lifecycle.SaveAsync(
            _ => Task.FromException(new IOException("Synthetic failure."))));
        Assert.False(await lifecycle.WaitForNavigationAsync());
        await lifecycle.SaveAsync(_ => Task.CompletedTask);
        Assert.True(await lifecycle.WaitForNavigationAsync());
        Assert.Equal(123m, benefit.MaximumCover);
    }

    private static async Task<(AppState State, BenefitFieldEditor.DismembermentEditor Editor)>
        CreateEditorAsync()
    {
        var services = new ServiceCollection();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        using var provider = services.BuildServiceProvider();
        var products = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(products);
        return (state, new BenefitFieldEditor.DismembermentEditor(state, products));
    }
}
