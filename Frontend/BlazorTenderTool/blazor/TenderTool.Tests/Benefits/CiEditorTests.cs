#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Schemes;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Benefits;

public sealed class CiEditorTests
{
    [Fact]
    public async Task InvalidFixedChoiceIsRejectedBeforeMutation()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>()
            .CreateCi();
        var category = state.AddCategory("Synthetic CI")!;
        state.ActiveQuote.SetAllocated("CI", category.Id, true);
        var benefit = Assert.IsType<CiCategory>(state.ActiveQuote.Benefit("CI", category.Id));
        var originalOption = benefit.ProductOption;

        var result = editor.TryEdit(
            category.Id, "product_option", ProductFieldValue.FromText("Not a valid choice"));

        Assert.False(result.Succeeded);
        Assert.Equal(originalOption, benefit.ProductOption);
    }

    [Fact]
    public async Task VariantsProjectChoicesAndEnforceGatesWithoutCrossQuoteMutation()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>().CreateCi();
        var product = Assert.IsType<Ci>(
            scope.ServiceProvider.GetRequiredService<ProductRegistry>().Get("CI"));
        var first = state.AddCategory("Synthetic standalone")!;
        var second = state.AddCategory("Synthetic accelerator")!;
        var standalone = state.ActiveQuote;
        standalone.SetAllocated("CI", first.Id, true);
        var firstBenefit = Assert.IsType<CiCategory>(standalone.Benefit("CI", first.Id));
        var firstFields = editor.GetFields(first.Id);
        Assert.Equal(product.FieldsFor(CiVariants.Standalone), firstFields.Select(field => field.Field));
        Assert.DoesNotContain(firstFields, field => field.Field.Key == "cover_to_continue");
        Assert.Empty(editor.GetFields(second.Id));
        Assert.False(editor.TryEdit(second.Id, "nra", ProductFieldValue.FromInteger(60)).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "cover_to_continue", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "reinstatement_period", ProductFieldValue.FromText("30 days")).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "benefit_multiple", ProductFieldValue.FromText("2")).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "nra", ProductFieldValue.FromText("Custom")).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "reinstatement_of_gla_cover", ProductFieldValue.FromBoolean(true)).Succeeded);
        var standaloneChoices = firstFields.Single(field => field.Field.Key == "reinstatement_period").Field.Choices!;
        var acceleratorSpec = product.FieldsFor(CiVariants.Accelerator)
            .Single(field => field.Key == "reinstatement_period");
        var acceleratorOnly = Assert.Single(acceleratorSpec.Choices!.Except(standaloneChoices).Take(1));
        Assert.False(editor.TryEdit(first.Id, "reinstatement_period", ProductFieldValue.FromText(acceleratorOnly)).Succeeded);
        Assert.Equal("30 days", firstBenefit.ReinstatementPeriod);

        var accelerator = state.AddQuote();
        accelerator.SetVariant("CI", CiVariants.Accelerator);
        accelerator.SetAllocated("CI", second.Id, true);
        var secondFields = editor.GetFields(second.Id);
        Assert.Equal(product.FieldsFor(CiVariants.Accelerator), secondFields.Select(field => field.Field));
        Assert.Contains(secondFields, field => field.Field.Key == "cover_to_continue");
        Assert.Equal([second], editor.GetAllocatedCategories());
        Assert.True(editor.TryEdit(second.Id, "cover_to_continue", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(second.Id, "reinstatement_of_gla_cover", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(second.Id, "reinstatement_period", ProductFieldValue.FromText(acceleratorOnly)).Succeeded);

        state.SetActive(0);
        Assert.Equal([first], editor.GetAllocatedCategories());
        Assert.True(firstBenefit.TryGetFieldValue("nra", out var nra));
        Assert.Equal(ProductFieldValue.FromText("Custom"), nra);
        Assert.Equal("30 days", firstBenefit.ReinstatementPeriod);
    }

    [Fact]
    public async Task SqliteRecoveryPreservesCiVariantsAndUnrelatedDetail()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>().CreateCi();
        var first = state.AddCategory("Synthetic standalone")!;
        var second = state.AddCategory("Synthetic accelerator")!;
        var firstQuote = state.ActiveQuote;
        firstQuote.SetAllocated("CI", first.Id, true);
        firstQuote.Benefits.SetBenefitDetail("CI", first.Id,
            new OrbProductDetail { BenefitStructure = "Synthetic untouched detail" });
        firstQuote.SetScheme(new Scheme { Details = new SchemeDetails { SchemeName = "Synthetic scheme" } });
        Assert.True(editor.TryEdit(first.Id, "nra", ProductFieldValue.FromText("Custom")).Succeeded);
        var secondQuote = state.AddQuote();
        secondQuote.SetVariant("CI", CiVariants.Accelerator);
        secondQuote.SetAllocated("CI", second.Id, true);
        Assert.True(editor.TryEdit(second.Id, "cover_to_continue", ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(second.Id, "benefit_multiple", ProductFieldValue.FromNumber(2.5m)).Succeeded);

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

        Assert.Equal(1, recovered.ActiveIndex);
        Assert.Equal(CiVariants.Standalone, recovered.Quotes[0].VariantOf("CI"));
        Assert.Equal(CiVariants.Accelerator, recovered.Quotes[1].VariantOf("CI"));
        Assert.True(recovered.Quotes[0].IsAllocated("CI", first.Id));
        Assert.True(recovered.Quotes[1].IsAllocated("CI", second.Id));
        var recoveredFirst = Assert.IsType<CiCategory>(recovered.Quotes[0].Benefit("CI", first.Id));
        Assert.True(recoveredFirst.TryGetFieldValue("nra", out var nra));
        Assert.Equal(ProductFieldValue.FromText("Custom"), nra);
        var recoveredSecond = Assert.IsType<CiCategory>(recovered.Quotes[1].Benefit("CI", second.Id));
        Assert.True(recoveredSecond.CoverToContinue);
        Assert.Equal(2.5m, recoveredSecond.BenefitMultiple);
        Assert.Equal("Synthetic scheme", recovered.Quotes[0].Scheme.Details.SchemeName);
        Assert.Equal("Synthetic untouched detail", Assert.IsType<OrbProductDetail>(
            recovered.Quotes[0].Benefits.GetBenefitDetail("CI", first.Id)).BenefitStructure);
        await recovery.ReleaseAsync();
    }

    private static async Task<ServiceProvider> CreateProviderAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        return services.BuildServiceProvider(validateScopes: true);
    }
}
