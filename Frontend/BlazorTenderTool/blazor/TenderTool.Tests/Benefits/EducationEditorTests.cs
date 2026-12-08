#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Benefits;

public sealed class EducationEditorTests
{
    [Fact]
    public async Task EducationProjectionChoicesAndGatesFollowActiveQuoteVariant()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var products = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>()
            .CreateEducation();
        var category = state.AddCategory("Synthetic education")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated("Education", category.Id, true);
        var product = Assert.IsType<Education>(products.Get("Education"));
        var benefit = Assert.IsType<EducationCategory>(
            quote.Benefit("Education", category.Id));
        var eacFields = editor.GetFields(category.Id);
        var eacCover = Assert.Single(
            product.FieldsFor(EducationVariants.Eac),
            field => field.Key == "cover_type");
        var guardianCover = Assert.Single(
            product.FieldsFor(EducationVariants.Guardian),
            field => field.Key == "cover_type");

        Assert.Equal(
            product.FieldsFor(EducationVariants.Eac),
            eacFields.Select(field => field.Field));
        Assert.NotSame(eacCover, guardianCover);
        Assert.Same(
            eacCover,
            Assert.Single(eacFields, field => field.Field.Key == "cover_type").Field);
        Assert.Contains(eacFields, field => field.Field.Key == "benefit_multiple");
        Assert.Contains(eacFields, field => field.Field.Key == "maximum_cover");
        Assert.NotEqual(eacCover.Choices, guardianCover.Choices);

        var eacChoice = eacCover.Choices!.First();
        var guardianChoice = guardianCover.Choices!.First();
        Assert.False(editor.TryEdit(
            category.Id,
            "cover_type",
            ProductFieldValue.FromText(guardianChoice)).Succeeded);

        quote.SetVariant("Education", EducationVariants.Guardian);
        var guardianFields = editor.GetFields(category.Id);
        Assert.Equal(
            product.FieldsFor(EducationVariants.Guardian),
            guardianFields.Select(field => field.Field));
        Assert.Same(
            guardianCover,
            Assert.Single(guardianFields, field => field.Field.Key == "cover_type").Field);
        Assert.DoesNotContain(
            guardianFields,
            field => field.Field.Key is "benefit_multiple" or "maximum_cover");
        Assert.False(editor.TryEdit(
            category.Id,
            "cover_type",
            ProductFieldValue.FromText(eacChoice)).Succeeded);
        Assert.False(editor.TryEdit(
            category.Id,
            "benefit_multiple",
            ProductFieldValue.FromNumber(1m)).Succeeded);
        Assert.True(editor.TryEdit(
            category.Id,
            "cover_type",
            ProductFieldValue.FromText(guardianChoice)).Succeeded);

        quote.SetVariant("Education", EducationVariants.Eac);
        Assert.Same(
            eacCover,
            Assert.Single(
                editor.GetFields(category.Id),
                field => field.Field.Key == "cover_type").Field);
        Assert.True(editor.TryEdit(
            category.Id,
            "cover_type",
            ProductFieldValue.FromText(eacChoice)).Succeeded);

        var multiple = Assert.Single(
            editor.GetFields(category.Id),
            field => field.Field.Key == "benefit_multiple");
        Assert.True(multiple.IsEnabled);
        Assert.True(editor.TryEdit(
            category.Id,
            "cover_type",
            ProductFieldValue.FromText("Cover in member data")).Succeeded);
        Assert.False(Assert.Single(
            editor.GetFields(category.Id),
            field => field.Field.Key == "benefit_multiple").IsEnabled);
        Assert.False(editor.TryEdit(
            category.Id,
            "benefit_multiple",
            ProductFieldValue.FromNumber(1m)).Succeeded);

        var nra = Assert.Single(
            product.FieldsFor(EducationVariants.Eac),
            field => field.Key == "nra");
        Assert.True(nra.Editable);
        Assert.True(editor.TryEdit(
            category.Id,
            "nra",
            ProductFieldValue.FromText(nra.Choices!.Single(choice => choice == "Custom"))).Succeeded);
        Assert.True(benefit.TryGetFieldValue("nra", out var customNra));
        Assert.Equal(ProductFieldValue.FromText("Custom"), customNra);

        Assert.False(Assert.Single(
            editor.GetFields(category.Id),
            field => field.Field.Key == "deferred_retirement_age").IsEnabled);
        Assert.True(editor.TryEdit(
            category.Id,
            "deferred_retirals",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(Assert.Single(
            editor.GetFields(category.Id),
            field => field.Field.Key == "deferred_retirement_age").IsEnabled);

        var outOfRange = editor.TryEdit(
            category.Id,
            "maximum_cover",
            ProductFieldValue.FromNumber(21_000_000m));
        Assert.True(outOfRange.Succeeded);
        Assert.Contains(outOfRange.Issues, issue => issue.Field == "maximum_cover");
        Assert.Equal(21_000_000m, benefit.MaximumCover);
    }

    [Fact]
    public async Task EducationAllocationsAndValuesStayScopedToActiveQuoteAndCategory()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>()
            .CreateEducation();
        var firstCategory = state.AddCategory("First education category")!;
        var secondCategory = state.AddCategory("Second education category")!;
        var unallocatedCategory = state.AddCategory("Unallocated education category")!;
        var firstQuote = state.ActiveQuote;
        firstQuote.SetAllocated("Education", firstCategory.Id, true);
        firstQuote.SetAllocated("Education", secondCategory.Id, true);
        Assert.True(editor.TryEdit(
            firstCategory.Id,
            "maximum_cover",
            ProductFieldValue.FromNumber(123_000m)).Succeeded);

        var secondQuote = state.AddQuote();
        secondQuote.SetVariant("Education", EducationVariants.Guardian);
        secondQuote.SetAllocated("Education", secondCategory.Id, true);
        Assert.Equal([secondCategory], editor.GetAllocatedCategories());
        Assert.True(editor.TryEdit(
            secondCategory.Id,
            "cover_type",
            ProductFieldValue.FromText("Guardian")).Succeeded);

        state.SetActive(0);
        Assert.Equal([firstCategory, secondCategory], editor.GetAllocatedCategories());
        Assert.Equal(
            123_000m,
            Assert.IsType<EducationCategory>(
                firstQuote.Benefit("Education", firstCategory.Id)).MaximumCover);
        Assert.Equal(
            "Multiple",
            Assert.IsType<EducationCategory>(
                firstQuote.Benefit("Education", secondCategory.Id)).CoverType);
        Assert.Equal(
            "Guardian",
            Assert.IsType<EducationCategory>(
                secondQuote.Benefit("Education", secondCategory.Id)).CoverType);
        Assert.Empty(editor.GetFields(unallocatedCategory.Id));
    }

    [Fact]
    public async Task SqliteRecoveryPreservesEducationVariantsAndUnrelatedQuoteState()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var products = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>()
            .CreateEducation();
        var firstCategory = state.AddCategory("Synthetic EAC")!;
        var secondCategory = state.AddCategory("Synthetic Guardian")!;
        var firstQuote = state.ActiveQuote;
        firstQuote.SetAllocated("Education", firstCategory.Id, true);
        firstQuote.SetAllocated("Accidental Death", secondCategory.Id, true);
        Assert.True(editor.TryEdit(
            firstCategory.Id,
            "cover_type",
            ProductFieldValue.FromText("Cover in member data")).Succeeded);
        Assert.True(editor.TryEdit(
            firstCategory.Id,
            "maximum_cover",
            ProductFieldValue.FromNumber(345_000m)).Succeeded);
        Assert.True(editor.TryEdit(
            firstCategory.Id,
            "deferred_retirals",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        var unrelatedEditor = new BenefitFieldEditor(state, products);
        Assert.True(unrelatedEditor.TryEdit(
            secondCategory.Id,
            "maximum_cover",
            ProductFieldValue.FromNumber(789_000m)).Succeeded);
        firstQuote.SetScheme(new Scheme
        {
            Details = new SchemeDetails { SchemeName = "Synthetic Scheme" },
            Commission = new CommissionSettings { PercentageApplied = 0.82m }
        });
        firstQuote.Members.SetSheetRows(
            "Synthetic Sheet",
            [new MemberRow { Name = "Synthetic Member", MemberId = "SYN-1" }]);
        state.Summary["fixture"] = "synthetic";

        var secondQuote = state.AddQuote();
        secondQuote.SetVariant("Education", EducationVariants.Guardian);
        secondQuote.SetAllocated("Education", secondCategory.Id, true);
        Assert.True(editor.TryEdit(
            secondCategory.Id,
            "cover_type",
            ProductFieldValue.FromText("Guardian")).Succeeded);
        Assert.True(editor.TryEdit(
            secondCategory.Id,
            "nra",
            ProductFieldValue.FromText("Custom")).Succeeded);
        secondQuote.Members.SetSheetRows(
            "Synthetic Sheet",
            [new MemberRow { Name = "Other Synthetic Member", MemberId = "SYN-2" }]);
        state.SetActive(1);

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

        Assert.Equal(1, recovered.ActiveIndex);
        Assert.Equal("synthetic", recovered.Summary["fixture"]?.GetValue<string>());
        Assert.Equal(
            ["Synthetic EAC", "Synthetic Guardian"],
            recovered.Categories.Items.Select(category => category.Name));
        Assert.Equal(EducationVariants.Eac, recovered.Quotes[0].VariantOf("Education"));
        Assert.Equal(EducationVariants.Guardian, recovered.Quotes[1].VariantOf("Education"));
        Assert.True(recovered.Quotes[0].IsAllocated("Education", firstCategory.Id));
        Assert.True(recovered.Quotes[1].IsAllocated("Education", secondCategory.Id));

        var recoveredEac = Assert.IsType<EducationCategory>(
            recovered.Quotes[0].Benefit("Education", firstCategory.Id));
        Assert.Equal("Cover in member data", recoveredEac.CoverType);
        Assert.Equal(345_000m, recoveredEac.MaximumCover);
        Assert.True(recoveredEac.DeferredRetirals);
        Assert.Equal("Synthetic Scheme", recovered.Quotes[0].Scheme.Details.SchemeName);
        Assert.Equal(0.82m, recovered.Quotes[0].Scheme.Commission.PercentageApplied);
        Assert.Equal(
            "Synthetic Member",
            Assert.Single(recovered.Quotes[0].Members.GetSheetRows("Synthetic Sheet")).Name);
        Assert.Equal(
            "Other Synthetic Member",
            Assert.Single(recovered.Quotes[1].Members.GetSheetRows("Synthetic Sheet")).Name);
        Assert.Equal(789_000m, Assert.IsType<AccidentalDeathCategory>(
            recovered.Quotes[0].Benefit("Accidental Death", secondCategory.Id)).MaximumCover);

        var recoveredGuardian = Assert.IsType<EducationCategory>(
            recovered.Quotes[1].Benefit("Education", secondCategory.Id));
        Assert.Equal("Guardian", recoveredGuardian.CoverType);
        Assert.True(recoveredGuardian.TryGetFieldValue("nra", out var customNra));
        Assert.Equal(ProductFieldValue.FromText("Custom"), customNra);
        await recovery.ReleaseAsync();
    }

    [Fact]
    public async Task PendingEducationDraftBlocksNavigationUntilRetryAndCommitsOnlyOnce()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var products = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>()
            .CreateEducation();
        var category = state.AddCategory("Pending Education")!;
        state.ActiveQuote.SetAllocated("Education", category.Id, true);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var sqlite = new SqliteAutosaveRepository(
            database, new StatePersistence(products), database.Options, database.Clock);
        var repository = new ProgressFileTestRepository(sqlite);
        var autosave = new LocalAutosaveSession(state, repository);
        await autosave.SaveAsync();
        var savedVersion = autosave.Current!.Version;
        var lifecycle = new BenefitFieldEditor.BenefitSaveLifecycle();
        var commitCount = 0;
        repository.RejectWrites = true;
        lifecycle.SetPendingFieldCommit(true);

        var mayNavigate = await lifecycle.WaitForNavigationAsync(async () =>
        {
            commitCount++;
            var edit = editor.TryEdit(
                category.Id,
                "maximum_cover",
                ProductFieldValue.FromNumber(234_000m));
            if (!edit.Succeeded)
            {
                lifecycle.SetPendingFieldCommit(false);
                return false;
            }

            try
            {
                await lifecycle.SaveAsync(_ => autosave.SaveAsync());
                return true;
            }
            catch (AutosaveException)
            {
                return true;
            }
            finally
            {
                lifecycle.SetPendingFieldCommit(false);
            }
        });

        Assert.False(mayNavigate);
        Assert.Equal(234_000m, Assert.IsType<EducationCategory>(
            state.ActiveQuote.Benefit("Education", category.Id)).MaximumCover);
        Assert.Equal(savedVersion, autosave.Current!.Version);

        repository.RejectWrites = false;
        await lifecycle.SaveAsync(_ => autosave.SaveAsync());
        Assert.True(await lifecycle.WaitForNavigationAsync());
        Assert.True(await lifecycle.WaitForNavigationAsync());
        Assert.Equal(1, commitCount);
        await autosave.ReleaseAsync();

        var recovered = new AppState(products);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(autosave.Current!);
        Assert.Equal(234_000m, Assert.IsType<EducationCategory>(
            recovered.ActiveQuote.Benefit("Education", category.Id)).MaximumCover);
        await recovery.ReleaseAsync();
        await lifecycle.DisposeAsync();
    }

    private static async Task<ServiceProvider> CreateProviderAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        return services.BuildServiceProvider(validateScopes: true);
    }
}
