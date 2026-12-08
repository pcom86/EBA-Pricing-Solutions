#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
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

public sealed class TipEditorTests
{
    [Fact]
    public async Task TipFieldsAndDetailsRemainIsolatedThroughSqliteRecovery()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var registry = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var fields = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>().CreateTip();
        var category = state.AddCategory("Synthetic TIP category")!;
        var other = state.AddCategory("Synthetic unallocated category")!;
        state.ActiveQuote.SetAllocated("TIP", category.Id, true);
        state.ActiveQuote.SetAllocated("GIP", category.Id, true);

        var metadata = fields.GetFields(category.Id).Select(item => item.Field).ToArray();
        Assert.Contains(metadata, field => field.Key == "payment_period");
        Assert.DoesNotContain(metadata, field => field.Key == "include_conversion_option");
        Assert.Equal([category.Id], fields.GetAllocatedCategories().Select(item => item.Id));
        Assert.False(fields.TryEdit(other.Id, "cover_type", ProductFieldValue.FromText("Scaled")).Succeeded);
        Assert.False(fields.TryEdit(category.Id, "cover_type", ProductFieldValue.FromText("invalid")).Succeeded);
        var paymentChoice = metadata.Single(field => field.Key == "payment_period").Choices!.First();
        Assert.True(fields.TryEdit(category.Id, "payment_period", ProductFieldValue.FromText(paymentChoice)).Succeeded);

        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(registry), database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        var details = new GipTipDetailEditor(
            state, scope.ServiceProvider.GetRequiredService<CategoryMasterData>(), session);
        var original = new GipTipBenefit();
        original.Extended.Layers[0].Pct = 0.42m;
        original.Hcc.NominalAmount = 123m;
        state.ActiveQuote.Benefits.SetBenefitDetail("TIP", category.Id, original);
        var (quote, draft) = details.Load("TIP", category.Id);
        draft.Initial.Layers[0].Pct = 0.65m;
        draft.Extended.Layers[0].Pct = 0.99m;
        await details.SaveAsync("TIP", category.Id, quote, draft);
        var entry = session.Current!;
        await session.ReleaseAsync();

        state.AddQuote().SetAllocated("TIP", other.Id, true);
        Assert.Equal([other.Id], fields.GetAllocatedCategories().Select(item => item.Id));
        Assert.False(fields.TryEdit(category.Id, "cover_type", ProductFieldValue.FromText("Flat")).Succeeded);

        var restored = new AppState(registry);
        var recovery = new LocalAutosaveSession(restored, repository);
        await recovery.RecoverAsync(entry);
        var tip = Assert.IsType<TipCategory>(restored.ActiveQuote.Benefit("TIP", category.Id));
        var detail = Assert.IsType<GipTipBenefit>(restored.ActiveQuote.Benefits.GetBenefitDetail("TIP", category.Id));
        Assert.Equal(paymentChoice, tip.PaymentPeriod);
        Assert.Equal(0.65m, detail.Initial.Layers[0].Pct);
        Assert.Equal(0.42m, detail.Extended.Layers[0].Pct);
        Assert.Equal(123m, detail.Hcc.NominalAmount);
        Assert.Null(restored.ActiveQuote.Benefits.GetBenefitDetail("GIP", category.Id));
        await recovery.ReleaseAsync();
    }
}
