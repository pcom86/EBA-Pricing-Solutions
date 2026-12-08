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

public sealed class LsdbEditorTests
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
            .CreateLsdb();
        var category = state.AddCategory("Synthetic LSDB")!;
        state.ActiveQuote.SetAllocated("LSDB", category.Id, true);
        var benefit = Assert.IsType<LsdbCategory>(
            state.ActiveQuote.Benefit("LSDB", category.Id));
        var originalCoverType = benefit.CoverType;

        var result = editor.TryEdit(
            category.Id, "cover_type", ProductFieldValue.FromText("Not a valid choice"));

        Assert.False(result.Succeeded);
        Assert.Equal(originalCoverType, benefit.CoverType);
    }

    [Fact]
    public async Task VariantsProjectRegisteredFieldsAndPreserveQuoteValues()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>()
            .CreateLsdb();
        var first = state.AddCategory("Synthetic first")!;
        var second = state.AddCategory("Synthetic second")!;
        var standalone = state.ActiveQuote;
        standalone.SetAllocated("LSDB", first.Id, true);
        var product = Assert.IsType<Lsdb>(registry.Get("LSDB"));
        var firstBenefit = Assert.IsType<LsdbCategory>(standalone.Benefit("LSDB", first.Id));
        Assert.Equal(product.FieldsFor(LsdbVariants.Standalone),
            editor.GetFields(first.Id).Select(field => field.Field));
        Assert.Equal(2m, firstBenefit.BenefitMultiple);
        Assert.Equal(70, firstBenefit.DeferredRetirementAge);
        Assert.Empty(editor.GetFields(second.Id));
        Assert.False(editor.TryEdit(second.Id, "nra", ProductFieldValue.FromInteger(60)).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "waiting_period", ProductFieldValue.FromInteger(999)).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "waiting_period", ProductFieldValue.FromText("6")).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "lsdb_installment_period", ProductFieldValue.FromText("40")).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "nra", ProductFieldValue.FromText("Custom")).Succeeded);

        var accelerator = state.AddQuote();
        accelerator.SetVariant("LSDB", LsdbVariants.Accelerator);
        accelerator.SetAllocated("LSDB", second.Id, true);
        var secondBenefit = Assert.IsType<LsdbCategory>(accelerator.Benefit("LSDB", second.Id));
        Assert.Equal(product.FieldsFor(LsdbVariants.Accelerator),
            editor.GetFields(second.Id).Select(field => field.Field));
        Assert.Equal(3m, secondBenefit.BenefitMultiple);
        Assert.Equal(75, secondBenefit.DeferredRetirementAge);
        Assert.Equal([second], editor.GetAllocatedCategories());
        Assert.True(editor.TryEdit(second.Id, "maximum_cover_amount",
            ProductFieldValue.FromNumber(123_000m)).Succeeded);

        state.SetActive(0);
        Assert.Equal([first], editor.GetAllocatedCategories());
        Assert.True(firstBenefit.TryGetFieldValue("nra", out var custom));
        Assert.Equal(ProductFieldValue.FromText("Custom"), custom);
        Assert.NotEqual(firstBenefit.MaximumCoverAmount, secondBenefit.MaximumCoverAmount);
    }

    [Fact]
    public async Task SqliteRecoveryPreservesVariantFlatValuesAndUnrelatedDetail()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>()
            .CreateLsdb();
        var first = state.AddCategory("Synthetic standalone")!;
        var second = state.AddCategory("Synthetic accelerator")!;
        var firstQuote = state.ActiveQuote;
        firstQuote.SetAllocated("LSDB", first.Id, true);
        firstQuote.Benefits.SetBenefitDetail("LSDB", first.Id,
            new OrbProductDetail { BenefitStructure = "Synthetic untouched detail" });
        firstQuote.SetScheme(new Scheme { Details = new SchemeDetails { SchemeName = "Synthetic scheme" } });
        Assert.True(editor.TryEdit(first.Id, "nra", ProductFieldValue.FromText("Custom")).Succeeded);
        var secondQuote = state.AddQuote();
        secondQuote.SetVariant("LSDB", LsdbVariants.Accelerator);
        secondQuote.SetAllocated("LSDB", second.Id, true);
        Assert.True(editor.TryEdit(second.Id, "maximum_cover_amount",
            ProductFieldValue.FromNumber(345_000m)).Succeeded);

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
        Assert.Equal(LsdbVariants.Standalone, recovered.Quotes[0].VariantOf("LSDB"));
        Assert.Equal(LsdbVariants.Accelerator, recovered.Quotes[1].VariantOf("LSDB"));
        Assert.True(recovered.Quotes[0].IsAllocated("LSDB", first.Id));
        Assert.True(recovered.Quotes[1].IsAllocated("LSDB", second.Id));
        var recoveredFirst = Assert.IsType<LsdbCategory>(recovered.Quotes[0].Benefit("LSDB", first.Id));
        Assert.True(recoveredFirst.TryGetFieldValue("nra", out var nra));
        Assert.Equal(ProductFieldValue.FromText("Custom"), nra);
        Assert.Equal(345_000m, Assert.IsType<LsdbCategory>(
            recovered.Quotes[1].Benefit("LSDB", second.Id)).MaximumCoverAmount);
        Assert.Equal("Synthetic scheme", recovered.Quotes[0].Scheme.Details.SchemeName);
        Assert.Equal("Synthetic untouched detail", Assert.IsType<OrbProductDetail>(
            recovered.Quotes[0].Benefits.GetBenefitDetail("LSDB", first.Id)).BenefitStructure);
        await recovery.ReleaseAsync();
    }

    private static async Task<ServiceProvider> CreateProviderAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        return services.BuildServiceProvider(validateScopes: true);
    }
}
