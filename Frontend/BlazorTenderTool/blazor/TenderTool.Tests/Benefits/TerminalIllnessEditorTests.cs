#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Benefits;

public sealed class TerminalIllnessEditorTests
{
    [Fact]
    public async Task ScopedEditorUsesTerminalIllnessRegistryMetadataAndAllocatedCategories()
    {
        using var provider = await CreateProviderAsync();
        using var firstScope = provider.CreateScope();
        var state = firstScope.ServiceProvider.GetRequiredService<AppState>();
        var editor = firstScope.ServiceProvider
            .GetRequiredService<BenefitFieldEditor.TerminalIllnessEditor>();
        var products = firstScope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var category = state.AddCategory("Allocated")!;
        state.ActiveQuote.SetAllocated("Terminal Illness Cover", category.Id, true);

        Assert.Equal([category], editor.GetAllocatedCategories());
        Assert.Equal(
            products.Get("Terminal Illness Cover")!.Fields,
            editor.GetFields(category.Id).Select(field => field.Field));
        Assert.Equal(6, editor.GetFields(category.Id).Count);
        Assert.Equal(
            products.Get("Terminal Illness Cover")!.Fields[0].Choices,
            editor.GetFields(category.Id)[0].Field.Choices);

        using var secondScope = provider.CreateScope();
        var secondState = secondScope.ServiceProvider.GetRequiredService<AppState>();
        var secondEditor = secondScope.ServiceProvider
            .GetRequiredService<BenefitFieldEditor.TerminalIllnessEditor>();
        Assert.NotSame(state, secondState);
        Assert.Empty(secondEditor.GetAllocatedCategories());
    }

    [Fact]
    public async Task UnsupportedChoicesAndUnavailableWritesDoNotMutateTheBenefit()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider
            .GetRequiredService<BenefitFieldEditor.TerminalIllnessEditor>();
        var allocated = state.AddCategory("Allocated")!;
        var unallocated = state.AddCategory("Unallocated")!;
        state.ActiveQuote.SetAllocated("Terminal Illness Cover", allocated.Id, true);
        var benefit = Assert.IsType<TerminalIllnessCategory>(
            state.ActiveQuote.Benefit("Terminal Illness Cover", allocated.Id));

        Assert.False(editor.TryEdit(allocated.Id, "cover_type",
            ProductFieldValue.FromText("Unknown")).Succeeded);
        Assert.False(editor.TryEdit(allocated.Id, "unknown_field",
            ProductFieldValue.FromText("value")).Succeeded);
        Assert.False(editor.TryEdit(allocated.Id, "first_year_of_cover",
            ProductFieldValue.FromText("true")).Succeeded);
        Assert.False(editor.TryEdit(unallocated.Id, "cover_type",
            ProductFieldValue.FromText("Multiple")).Succeeded);
        Assert.Equal("Set equal to GLA Cover", benefit.CoverType);
        Assert.False(benefit.FirstYearOfCover);
    }

    [Fact]
    public async Task MultipleGateRetainsValueAndLockedAllocatedFieldsRemainEditable()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider
            .GetRequiredService<BenefitFieldEditor.TerminalIllnessEditor>();
        var category = state.AddCategory("Allocated")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated("Terminal Illness Cover", category.Id, true);
        var benefit = Assert.IsType<TerminalIllnessCategory>(
            quote.Benefit("Terminal Illness Cover", category.Id));

        Assert.True(editor.TryEdit(category.Id, "cover_type",
            ProductFieldValue.FromText("Multiple")).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(4.5m)).Succeeded);
        Assert.True(editor.TryEdit(category.Id, "cover_type",
            ProductFieldValue.FromText("Set equal to GLA Cover")).Succeeded);
        Assert.False(editor.GetFields(category.Id).Single(field =>
            field.Field.Key == "benefit_multiple").IsEnabled);
        Assert.False(editor.TryEdit(category.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(5m)).Succeeded);
        Assert.Equal(4.5m, benefit.BenefitMultiple);

        quote.SetLocked("Terminal Illness Cover", category.Id, true);
        Assert.True(editor.TryEdit(category.Id, "first_year_of_cover",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(quote.IsAllocated("Terminal Illness Cover", category.Id));
        Assert.True(quote.IsLocked("Terminal Illness Cover", category.Id));
    }

    [Fact]
    public async Task BooleanValuesAndNumericValidationRemainQuoteScoped()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider
            .GetRequiredService<BenefitFieldEditor.TerminalIllnessEditor>();
        var firstCategory = state.AddCategory("First quote category")!;
        state.ActiveQuote.SetAllocated("Terminal Illness Cover", firstCategory.Id, true);
        var secondQuote = state.AddQuote();
        var secondCategory = state.AddCategory("Second quote category")!;
        secondQuote.SetAllocated("Terminal Illness Cover", secondCategory.Id, true);
        var secondBenefit = Assert.IsType<TerminalIllnessCategory>(
            secondQuote.Benefit("Terminal Illness Cover", secondCategory.Id));
        Assert.True(editor.TryEdit(secondCategory.Id, "first_year_of_cover",
            ProductFieldValue.FromBoolean(true)).Succeeded);

        state.SetActive(0);
        var firstBenefit = Assert.IsType<TerminalIllnessCategory>(
            state.ActiveQuote.Benefit("Terminal Illness Cover", firstCategory.Id));
        Assert.Equal([firstCategory], editor.GetAllocatedCategories());
        foreach (var key in new[]
        {
            "first_year_of_cover",
            "spread_initial_year_cost",
            "initial_year_cost_spread_already"
        })
        {
            Assert.True(editor.TryEdit(firstCategory.Id, key,
                ProductFieldValue.FromBoolean(true)).Succeeded);
            Assert.Equal(ProductFieldValueKind.Boolean,
                editor.GetFields(firstCategory.Id).Single(field => field.Field.Key == key)
                    .Value!.Value.Kind);
            Assert.True(editor.TryEdit(firstCategory.Id, key,
                ProductFieldValue.FromBoolean(false)).Succeeded);
        }

        Assert.True(editor.TryEdit(firstCategory.Id, "cover_type",
            ProductFieldValue.FromText("Multiple")).Succeeded);
        var outOfRange = editor.TryEdit(firstCategory.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(11m));
        Assert.True(outOfRange.Succeeded);
        Assert.Contains(outOfRange.Issues, issue => issue.Field == "benefit_multiple");
        Assert.Equal(11m, firstBenefit.BenefitMultiple);
        Assert.True(secondBenefit.FirstYearOfCover);
        Assert.False(firstBenefit.FirstYearOfCover);
    }

    [Fact]
    public async Task SqliteRecoveryPreservesBothQuotesAndUnrelatedTenderState()
    {
        using var provider = await CreateProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var products = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var editor = scope.ServiceProvider
            .GetRequiredService<BenefitFieldEditor.TerminalIllnessEditor>();
        var firstCategory = state.AddCategory("First")!;
        var secondCategory = state.AddCategory("Second")!;
        state.ActiveQuote.SetAllocated("Terminal Illness Cover", firstCategory.Id, true);
        state.ActiveQuote.SetAllocated("Accidental Death", secondCategory.Id, true);
        Assert.True(new BenefitFieldEditor(state, products).TryEdit(
            secondCategory.Id, "maximum_cover", ProductFieldValue.FromNumber(123456m)).Succeeded);
        Assert.True(editor.TryEdit(firstCategory.Id, "first_year_of_cover",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(firstCategory.Id, "spread_initial_year_cost",
            ProductFieldValue.FromBoolean(false)).Succeeded);
        Assert.True(editor.TryEdit(firstCategory.Id, "initial_year_cost_spread_already",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        state.ActiveQuote.SetLocked("Terminal Illness Cover", firstCategory.Id, true);

        var secondQuote = state.AddQuote();
        secondQuote.SetAllocated("Terminal Illness Cover", secondCategory.Id, true);
        Assert.True(editor.TryEdit(secondCategory.Id, "cover_type",
            ProductFieldValue.FromText("Multiple")).Succeeded);
        Assert.True(editor.TryEdit(secondCategory.Id, "benefit_multiple",
            ProductFieldValue.FromNumber(6m)).Succeeded);
        Assert.True(editor.TryEdit(secondCategory.Id, "spread_initial_year_cost",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(secondCategory.Id, "first_year_of_cover",
            ProductFieldValue.FromBoolean(false)).Succeeded);
        Assert.True(editor.TryEdit(secondCategory.Id, "initial_year_cost_spread_already",
            ProductFieldValue.FromBoolean(false)).Succeeded);
        state.Summary["fixture"] = "synthetic";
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
        var firstBenefit = Assert.IsType<TerminalIllnessCategory>(
            recovered.Quotes[0].Benefit("Terminal Illness Cover", firstCategory.Id));
        var secondBenefit = Assert.IsType<TerminalIllnessCategory>(
            recovered.Quotes[1].Benefit("Terminal Illness Cover", secondCategory.Id));
        Assert.True(firstBenefit.FirstYearOfCover);
        Assert.False(firstBenefit.SpreadInitialYearCost);
        Assert.True(firstBenefit.InitialYearCostSpreadAlready);
        Assert.Equal("Set equal to GLA Cover", firstBenefit.CoverType);
        Assert.Equal(2m, firstBenefit.BenefitMultiple);
        Assert.True(recovered.Quotes[0].IsLocked("Terminal Illness Cover", firstCategory.Id));
        Assert.Equal("Multiple", secondBenefit.CoverType);
        Assert.Equal(6m, secondBenefit.BenefitMultiple);
        Assert.False(secondBenefit.FirstYearOfCover);
        Assert.True(secondBenefit.SpreadInitialYearCost);
        Assert.False(secondBenefit.InitialYearCostSpreadAlready);
        Assert.Equal(123456m, Assert.IsType<AccidentalDeathCategory>(
            recovered.Quotes[0].Benefit("Accidental Death", secondCategory.Id)).MaximumCover);
        await recovery.ReleaseAsync();
    }

    [Fact]
    public async Task PendingNumericDraftCommitsOnceAndPersistsBeforeNavigationIsAllowed()
    {
        await using var fixture = await PendingCommitFixture.CreateAsync();
        const decimal draft = 12345678m;
        var commitCount = 0;
        var saveCompleted = false;
        var saveStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var completeSave = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Lifecycle.SetPendingFieldCommit(true);

        var navigationTask = fixture.Lifecycle.WaitForNavigationAsync(async () =>
        {
            commitCount++;
            try
            {
                var edit = fixture.Editor.TryEdit(
                    fixture.Category.Id, "maximum_cover", ProductFieldValue.FromNumber(draft));
                Assert.True(edit.Succeeded);
                await fixture.Lifecycle.SaveAsync(async _ =>
                {
                    saveStarted.TrySetResult();
                    await completeSave.Task;
                    await fixture.Autosave.SaveAsync();
                });
                saveCompleted = true;
                return true;
            }
            finally
            {
                fixture.Lifecycle.SetPendingFieldCommit(false);
            }
        });

        await saveStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(navigationTask.IsCompleted);
        Assert.False(saveCompleted);
        completeSave.TrySetResult();
        var mayNavigate = await navigationTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(mayNavigate);
        Assert.True(saveCompleted);
        Assert.Equal(1, commitCount);
        Assert.Equal(draft, fixture.Benefit.MaximumCover);
        Assert.True(await fixture.Lifecycle.WaitForNavigationAsync());
        Assert.Equal(1, commitCount);
        var recovered = await fixture.RecoverAsync();
        Assert.Equal(draft, Assert.IsType<TerminalIllnessCategory>(
            recovered.ActiveQuote.Benefit("Terminal Illness Cover", fixture.Category.Id)).MaximumCover);
    }

    [Fact]
    public async Task InvalidPendingDraftBlocksNavigationAndLeavesSavedStateUnchanged()
    {
        await using var fixture = await PendingCommitFixture.CreateAsync();
        var original = fixture.Benefit.CoverType;
        var savedVersion = fixture.Autosave.Current!.Version;
        string? validationError = null;
        fixture.Lifecycle.SetPendingFieldCommit(true);

        var mayNavigate = await fixture.Lifecycle.WaitForNavigationAsync(() =>
        {
            var edit = fixture.Editor.TryEdit(
                fixture.Category.Id, "cover_type", ProductFieldValue.FromText("Unregistered"));
            validationError = edit.Error;
            fixture.Lifecycle.SetPendingFieldCommit(false);
            return Task.FromResult(edit.Succeeded);
        });

        Assert.False(mayNavigate);
        Assert.False(string.IsNullOrWhiteSpace(validationError));
        Assert.Equal(original, fixture.Benefit.CoverType);
        Assert.Equal(savedVersion, fixture.Autosave.Current!.Version);
        var recovered = await fixture.RecoverAsync();
        Assert.Equal(original, Assert.IsType<TerminalIllnessCategory>(
            recovered.ActiveQuote.Benefit("Terminal Illness Cover", fixture.Category.Id)).CoverType);

        fixture.Lifecycle.SetPendingFieldCommit(true);
        var correctedDraft = await fixture.Lifecycle.WaitForNavigationAsync(async () =>
        {
            var edit = fixture.Editor.TryEdit(
                fixture.Category.Id, "cover_type", ProductFieldValue.FromText("Multiple"));
            if (edit.Succeeded) await fixture.Lifecycle.SaveAsync(_ => fixture.Autosave.SaveAsync());
            fixture.Lifecycle.SetPendingFieldCommit(false);
            return edit.Succeeded;
        });
        Assert.True(correctedDraft);
        Assert.Equal("Multiple", fixture.Benefit.CoverType);
    }

    [Fact]
    public async Task FailedPendingDraftSaveBlocksNavigationUntilRetryAndConsumesCommitOnce()
    {
        await using var fixture = await PendingCommitFixture.CreateAsync();
        const decimal draft = 2345678m;
        var savedVersion = fixture.Autosave.Current!.Version;
        var commitCount = 0;
        var saveFailed = false;
        fixture.Repository.RejectWrites = true;
        fixture.Lifecycle.SetPendingFieldCommit(true);

        var mayNavigate = await fixture.Lifecycle.WaitForNavigationAsync(async () =>
        {
            commitCount++;
            var edit = fixture.Editor.TryEdit(
                fixture.Category.Id, "maximum_cover", ProductFieldValue.FromNumber(draft));
            if (!edit.Succeeded) return false;
            try
            {
                await fixture.Lifecycle.SaveAsync(_ => fixture.Autosave.SaveAsync());
            }
            catch (AutosaveException)
            {
                saveFailed = true;
            }
            finally
            {
                fixture.Lifecycle.SetPendingFieldCommit(false);
            }
            return true;
        });

        Assert.False(mayNavigate);
        Assert.True(saveFailed);
        Assert.Equal(draft, fixture.Benefit.MaximumCover);
        Assert.Equal(savedVersion, fixture.Autosave.Current!.Version);
        fixture.Repository.RejectWrites = false;
        await fixture.Lifecycle.SaveAsync(_ => fixture.Autosave.SaveAsync());
        Assert.True(await fixture.Lifecycle.WaitForNavigationAsync());
        Assert.True(await fixture.Lifecycle.WaitForNavigationAsync());
        Assert.Equal(1, commitCount);
        var recovered = await fixture.RecoverAsync();
        Assert.Equal(draft, Assert.IsType<TerminalIllnessCategory>(
            recovered.ActiveQuote.Benefit("Terminal Illness Cover", fixture.Category.Id)).MaximumCover);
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
            BenefitFieldEditor.TerminalIllnessEditor editor,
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
        public BenefitFieldEditor.TerminalIllnessEditor Editor { get; }
        public Category Category { get; }
        public ProgressFileTestRepository Repository { get; }
        public LocalAutosaveSession Autosave { get; }
        public BenefitFieldEditor.BenefitSaveLifecycle Lifecycle { get; }
        public TerminalIllnessCategory Benefit => Assert.IsType<TerminalIllnessCategory>(
            State.ActiveQuote.Benefit("Terminal Illness Cover", Category.Id));

        public static async Task<PendingCommitFixture> CreateAsync()
        {
            var provider = await CreateProviderAsync();
            var scope = provider.CreateScope();
            var services = scope.ServiceProvider;
            var state = services.GetRequiredService<AppState>();
            var editor = services.GetRequiredService<BenefitFieldEditor.TerminalIllnessEditor>();
            var products = services.GetRequiredService<ProductRegistry>();
            var category = state.AddCategory("Pending commit")!;
            state.ActiveQuote.SetAllocated("Terminal Illness Cover", category.Id, true);
            var database = await AutosaveTestDatabase.CreateAsync();
            var sqlite = new SqliteAutosaveRepository(
                database, new StatePersistence(products), database.Options, database.Clock);
            var repository = new ProgressFileTestRepository(sqlite);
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
