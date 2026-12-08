#nullable enable

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Products;
using TenderTool.Domain.Schemes;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class QuoteStatePersistenceTests
{
    [Fact]
    public async Task ScopedServiceMutationsRoundTripThroughTheSharedAppState()
    {
        using var provider = new ServiceCollection()
            .AddTenderToolApplication()
            .BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
        using var scope = provider.CreateScope();
        using var otherScope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var service = scope.ServiceProvider.GetRequiredService<QuoteService>();
        state.AddCategory("Synthetic category");
        state.Summary["label"] = "Local draft";
        Assert.True(service.TryRenameActiveQuote("Source").Succeeded);
        Assert.True(service.TryAddQuote().Succeeded);
        Assert.True(service.TryRenameActiveQuote("Renewal").Succeeded);
        Assert.True(service.TryDuplicateActiveQuote().Succeeded);
        Assert.True(service.TryDeleteQuote(1).Succeeded);
        Assert.Same(state.ActiveQuote, service.ActiveQuote);
        Assert.Equal(["Source", "Quote 3"], state.Quotes.Select(quote => quote.Name));
        Assert.Equal(1, state.ActiveIndex);

        var persistence = new StatePersistence();
        var bytes = await persistence.SaveStateBytesAsync(state);
        var restored = await persistence.LoadStateBytesAsync(bytes);

        Assert.Equal(["Source", "Quote 3"], restored.Quotes.Select(quote => quote.Name));
        Assert.Equal(1, restored.ActiveIndex);
        Assert.Equal("Quote 3", restored.ActiveQuote.Name);
        Assert.Equal("Synthetic category", Assert.Single(restored.Categories.Items).Name);
        Assert.Equal("Local draft", restored.Summary["label"]!.GetValue<string>());
        var otherState = otherScope.ServiceProvider.GetRequiredService<AppState>();
        Assert.Equal("Quote 1", Assert.Single(otherState.Quotes).Name);
        Assert.Empty(otherState.Categories.Items);
        Assert.Empty(otherState.Summary);
    }

    [Fact]
    public async Task PortedQuoteIsPersistedAndRecoveredFromSqliteAutosave()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var state = CreatePortedState();
        var service = new QuoteService(state);
        Assert.True(service.TryAddPortedQuote(0, 1).Succeeded);
        var session = new LocalAutosaveSession(state, repository);

        await session.SaveAsync();

        var saved = session.Current!;
        var persisted = await ReadStoredSnapshot(database, saved);
        AssertPortedQuotes(persisted);
        await session.ReleaseAsync();
        var recovered = new AppState();
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        AssertPortedQuotes(recovered);
        AssertIndependentAfterRecovery(recovered);
        await recovery.ReleaseAsync();
    }

    [Fact]
    public async Task AccidentalDeathValuesAndSurroundingStateSurviveSqliteRecovery()
    {
        var products = await LoadProductRegistryAsync();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database,
            new StatePersistence(products),
            database.Options,
            database.Clock);
        var state = CreateAccidentalDeathState(products);
        var secondCategory = new CategoryId(CategoryId.FirstCode + 1);
        var editor = new BenefitFieldEditor(state, products);
        Assert.True(editor.TryEdit(
            secondCategory,
            "maximum_cover",
            ProductFieldValue.FromNumber(275000m)).Succeeded);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();

        var saved = session.Current!;
        var snapshot = await ReadStoredSnapshot(database, saved, products);
        AssertAccidentalDeathSnapshot(snapshot);
        await session.ReleaseAsync();

        var recovered = new AppState(products);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        AssertAccidentalDeathSnapshot(recovered);
        await recovery.ReleaseAsync();
    }

    [Fact]
    public async Task AccidentalDisabilityValuesAndQuoteIsolationSurviveSqliteRecovery()
    {
        var products = await LoadProductRegistryAsync();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(products), database.Options, database.Clock);
        var state = new AppState(products);
        var firstCategory = state.AddCategory("Disability first")!.Id;
        var secondCategory = state.AddCategory("Disability second")!.Id;
        state.Summary["label"] = "Disability summary";
        var firstQuote = state.ActiveQuote;
        SetAccidentalDisability(firstQuote, firstCategory, "Multiple", 1.5m, 125000m);
        firstQuote.SetScheme(new Scheme
        {
            Details = new SchemeDetails { SchemeName = "Disability source scheme" }
        });
        firstQuote.Members.SetSheetRows("Member Data",
            [new MemberRow { Name = "Disability member", MemberId = "DIS-1" }]);
        firstQuote.PremiumRefund.LossesCarriedForward = string.Empty;
        firstQuote.PremiumRefund.Applies["Synthetic disability"] = true;
        var secondQuote = state.AddQuote();
        SetAccidentalDisability(secondQuote, secondCategory, "Age Bands", 1.75m, 450000m);
        secondQuote.SetScheme(new Scheme
        {
            Details = new SchemeDetails { SchemeName = "Disability renewal scheme" }
        });
        secondQuote.PremiumRefund.LossesCarriedForward = "unmatched";

        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        AssertAccidentalDisabilitySnapshot(
            await ReadStoredSnapshot(database, saved, products));
        await session.ReleaseAsync();

        var recovered = new AppState(products);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        AssertAccidentalDisabilitySnapshot(recovered);
        await recovery.ReleaseAsync();
    }

    private static async Task<ProductRegistry> LoadProductRegistryAsync()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection()
            .AddLocalProducts(references)
            .BuildServiceProvider();
        return provider.GetRequiredService<ProductRegistry>();
    }

    private static AppState CreateAccidentalDeathState(ProductRegistry products)
    {
        var state = new AppState(products);
        var firstCategory = state.AddCategory("Synthetic first")!.Id;
        var secondCategory = state.AddCategory("Synthetic second")!.Id;
        state.Summary["label"] = "Synthetic summary";
        AddFirstAccidentalDeathQuote(state.ActiveQuote, firstCategory);
        AddSecondAccidentalDeathQuote(state, secondCategory);
        return state;
    }

    private static void AddFirstAccidentalDeathQuote(
        Quote quote,
        CategoryId category)
    {
        quote.SetAllocated("Accidental Death", category, true);
        quote.SetLocked("Accidental Death", category, true);
        var benefit = Assert.IsType<AccidentalDeathCategory>(
            quote.Benefit("Accidental Death", category));
        benefit.CoverType = "Multiple";
        benefit.BenefitMultiple = 2.5m;
        benefit.MaximumCover = 125000m;
        quote.SetScheme(new Scheme
        {
            Details = new SchemeDetails { SchemeName = "Synthetic source scheme" }
        });
        quote.Members.SetSheetRows("Member Data",
            [new MemberRow { Name = "Synthetic member", MemberId = "SYN-1" }]);
        quote.PremiumRefund.LossesCarriedForward = string.Empty;
        quote.PremiumRefund.Applies["Synthetic product"] = true;
    }

    private static void AddSecondAccidentalDeathQuote(
        AppState state,
        CategoryId category)
    {
        var quote = state.AddQuote();
        quote.SetAllocated("Accidental Death", category, true);
        var benefit = Assert.IsType<AccidentalDeathCategory>(
            quote.Benefit("Accidental Death", category));
        benefit.CoverType = "Age Bands";
        benefit.BenefitMultiple = 4m;
        benefit.MaximumCover = 250000m;
        quote.SetScheme(new Scheme
        {
            Details = new SchemeDetails { SchemeName = "Synthetic renewal scheme" }
        });
    }

    private static AppState CreatePortedState()
    {
        var state = new AppState();
        state.AddCategory("Synthetic shared category");
        var benefits = state.ActiveQuote;
        var category = new CategoryId(CategoryId.FirstCode);
        benefits.SetAllocated("GLA", category, true);
        benefits.SetLocked("GLA", category, true);
        benefits.SchemeCodes["GLA"] = "benefit-source-code";
        benefits.PreferredVariants["LSDB"] = "accelerator";
        benefits.Benefits.SetBenefitCell("GIP", category,
            new GipTipBenefit { Initial = new PeriodDef { DisabilityType = "Benefit source" } });
        benefits.PremiumRefund.LossesCarriedForward = string.Empty;
        benefits.PremiumRefund.Applies["synthetic"] = true;
        var members = state.AddQuote();
        members.Members.SetSheetRows("Member Data",
            [new MemberRow { Name = "Member source", MemberId = "MEMBER-2", MemberRowId = "row-2" }]);
        members.Members.Lineage = new QuoteLineage
        {
            SourceDatasetId = "sqlite-source-dataset",
            QuoteDatasetId = "sqlite-source-quote",
            CreatedAt = "2026-03-01T00:00:00Z"
        };
        state.AddQuote().SetScheme(new Scheme
        {
            Details = new SchemeDetails { SchemeName = "Currently active Scheme" }
        });
        return state;
    }

    private static async Task<AppState> ReadStoredSnapshot(
        AutosaveTestDatabase database,
        AutosaveEntry saved,
        ProductRegistry? products = null)
    {
        await using var context = database.CreateDbContext();
        var entity = await context.Autosaves.AsNoTracking()
            .SingleAsync(item => item.WorkspaceId == saved.WorkspaceId);
        return await new StatePersistence(products).LoadStateBytesAsync(entity.Snapshot);
    }

    private static void SetAccidentalDisability(
        Quote quote,
        CategoryId category,
        string coverType,
        decimal multiple,
        decimal maximum)
    {
        quote.SetAllocated("Accidental Disability", category, true);
        quote.SetLocked("Accidental Disability", category, true);
        var benefit = Assert.IsType<AccidentalDisabilityCategory>(
            quote.Benefit("Accidental Disability", category));
        benefit.CoverType = coverType;
        benefit.BenefitMultiple = multiple;
        benefit.MaximumCover = maximum;
    }

    private static void AssertAccidentalDisabilitySnapshot(AppState state)
    {
        var firstCategory = new CategoryId(CategoryId.FirstCode);
        var secondCategory = new CategoryId(CategoryId.FirstCode + 1);
        var firstQuote = state.Quotes[0];
        var secondQuote = state.Quotes[1];
        Assert.Equal(1, state.ActiveIndex);
        Assert.Equal("Disability summary", state.Summary["label"]!.GetValue<string>());
        Assert.Equal(["Disability first", "Disability second"],
            state.Categories.Items.Select(category => category.Name));
        Assert.True(firstQuote.IsAllocated("Accidental Disability", firstCategory));
        Assert.True(firstQuote.IsLocked("Accidental Disability", firstCategory));
        Assert.False(firstQuote.IsAllocated("Accidental Disability", secondCategory));
        Assert.False(secondQuote.IsAllocated("Accidental Disability", firstCategory));
        Assert.True(secondQuote.IsAllocated("Accidental Disability", secondCategory));
        Assert.True(secondQuote.IsLocked("Accidental Disability", secondCategory));
        var firstBenefit = Assert.IsType<AccidentalDisabilityCategory>(
            firstQuote.Benefit("Accidental Disability", firstCategory));
        var secondBenefit = Assert.IsType<AccidentalDisabilityCategory>(
            secondQuote.Benefit("Accidental Disability", secondCategory));
        Assert.Equal(("Multiple", 1.5m, 125000m),
            (firstBenefit.CoverType, firstBenefit.BenefitMultiple, firstBenefit.MaximumCover));
        Assert.Equal(("Age Bands", 1.75m, 450000m),
            (secondBenefit.CoverType, secondBenefit.BenefitMultiple, secondBenefit.MaximumCover));
        Assert.Equal("Disability source scheme", firstQuote.Scheme.Details.SchemeName);
        Assert.Equal("Disability renewal scheme", secondQuote.Scheme.Details.SchemeName);
        Assert.Equal("Disability member",
            Assert.Single(firstQuote.Members.GetSheetRows("Member Data")).Name);
        Assert.Equal(string.Empty, firstQuote.PremiumRefund.LossesCarriedForward);
        Assert.Equal("unmatched", secondQuote.PremiumRefund.LossesCarriedForward);
        Assert.True(firstQuote.PremiumRefund.Applies["Synthetic disability"]);
    }

    private static void AssertAccidentalDeathSnapshot(AppState state)
    {
        var firstCategory = new CategoryId(CategoryId.FirstCode);
        var secondCategory = new CategoryId(CategoryId.FirstCode + 1);
        var firstQuote = state.Quotes[0];
        var secondQuote = state.Quotes[1];
        var firstBenefit = Assert.IsType<AccidentalDeathCategory>(
            firstQuote.Benefit("Accidental Death", firstCategory));
        var secondBenefit = Assert.IsType<AccidentalDeathCategory>(
            secondQuote.Benefit("Accidental Death", secondCategory));

        Assert.Equal(1, state.ActiveIndex);
        Assert.Equal("Synthetic summary", state.Summary["label"]!.GetValue<string>());
        Assert.True(firstQuote.IsAllocated("Accidental Death", firstCategory));
        Assert.True(firstQuote.IsLocked("Accidental Death", firstCategory));
        Assert.Equal("Multiple", firstBenefit.CoverType);
        Assert.Equal(2.5m, firstBenefit.BenefitMultiple);
        Assert.Equal(125000m, firstBenefit.MaximumCover);
        Assert.Equal("Age Bands", secondBenefit.CoverType);
        Assert.Equal(4m, secondBenefit.BenefitMultiple);
        Assert.Equal(275000m, secondBenefit.MaximumCover);
        Assert.Equal("Synthetic source scheme", firstQuote.Scheme.Details.SchemeName);
        Assert.Equal("Synthetic renewal scheme", secondQuote.Scheme.Details.SchemeName);
        Assert.Equal(
            "Synthetic member",
            Assert.Single(firstQuote.Members.GetSheetRows("Member Data")).Name);
        Assert.Equal(string.Empty, firstQuote.PremiumRefund.LossesCarriedForward);
        Assert.True(firstQuote.PremiumRefund.Applies["Synthetic product"]);
        Assert.Equal(2, state.Categories.Count);
    }

    private static void AssertPortedQuotes(AppState state)
    {
        Assert.Equal(["Quote 1", "Quote 2", "Quote 3", "Quote 4"],
            state.Quotes.Select(quote => quote.Name));
        Assert.Equal(3, state.ActiveIndex);
        var category = new CategoryId(CategoryId.FirstCode);
        var benefitSource = state.Quotes[0];
        var memberSource = state.Quotes[1];
        var ported = state.ActiveQuote;
        Assert.Equal("Currently active Scheme", ported.Scheme.Details.SchemeName);
        Assert.True(ported.IsAllocated("GLA", category));
        Assert.True(ported.IsLocked("GLA", category));
        Assert.Equal("benefit-source-code", ported.SchemeCodes["GLA"]);
        Assert.Equal("accelerator", ported.PreferredVariants["LSDB"]);
        Assert.Equal(string.Empty, ported.PremiumRefund.LossesCarriedForward);
        Assert.True(ported.PremiumRefund.Applies["synthetic"]);
        Assert.Equal("Benefit source",
            Assert.IsType<GipTipBenefit>(ported.Benefits.GetBenefitCell("GIP", category))
                .Initial.DisabilityType);
        Assert.Equal("Member source", Assert.Single(
            ported.Members.GetSheetRows("Member Data")).Name);
        Assert.Equal(memberSource.Members.Lineage!.QuoteDatasetId,
            ported.Members.Lineage!.DerivedFromDatasetId);
        Assert.Equal(benefitSource.SchemeCodes["GLA"], ported.SchemeCodes["GLA"]);
    }

    private static void AssertIndependentAfterRecovery(AppState state)
    {
        var category = new CategoryId(CategoryId.FirstCode);
        var benefitSource = state.Quotes[0];
        var memberSource = state.Quotes[1];
        var ported = state.ActiveQuote;
        Assert.NotSame(benefitSource.Benefits.GetBenefitCell("GIP", category),
            ported.Benefits.GetBenefitCell("GIP", category));
        Assert.NotSame(memberSource.Members.GetSheetRows("Member Data")[0],
            ported.Members.GetSheetRows("Member Data")[0]);
        Assert.NotSame(benefitSource.PremiumRefund.Applies, ported.PremiumRefund.Applies);
        Assert.Equal(1, state.Categories.Count);
    }
}
