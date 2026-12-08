#nullable enable

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Benefits;

public sealed class BenefitFieldEditorTests
{
    [Fact]
    public async Task NavigationWaitsForSaveAndBlocksFailureUntilRetrySucceeds()
    {
        var (state, editor, _) = await CreateEditorAsync();
        var category = state.AddCategory("Synthetic category")!;
        state.ActiveQuote.SetAllocated("Accidental Death", category.Id, true);
        var benefit = Assert.IsType<AccidentalDeathCategory>(
            state.ActiveQuote.Benefit("Accidental Death", category.Id));
        Assert.True(editor.TryEdit(
            category.Id,
            "maximum_cover",
            ProductFieldValue.FromNumber(225000m)).Succeeded);

        var lifecycle = new BenefitFieldEditor.BenefitSaveLifecycle();
        var saveStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var completeSave = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var saveTask = lifecycle.SaveAsync(async _ =>
        {
            saveStarted.TrySetResult();
            await completeSave.Task;
        });
        await saveStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var navigationTask = lifecycle.WaitForNavigationAsync();

        Assert.False(navigationTask.IsCompleted);
        completeSave.TrySetResult();
        await saveTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(await navigationTask.WaitAsync(TimeSpan.FromSeconds(5)));

        var failedSaveStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var failSave = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var failedSave = lifecycle.SaveAsync(async _ =>
        {
            failedSaveStarted.TrySetResult();
            await failSave.Task;
            throw new IOException("Synthetic save failure.");
        });
        await failedSaveStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var blockedNavigation = lifecycle.WaitForNavigationAsync();
        Assert.False(blockedNavigation.IsCompleted);
        failSave.TrySetResult();
        await Assert.ThrowsAsync<IOException>(() => failedSave);
        Assert.False(await blockedNavigation.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(225000m, benefit.MaximumCover);
        var retryTask = lifecycle.SaveAsync(_ => Task.CompletedTask);
        Assert.True(await lifecycle.WaitForNavigationAsync());
        await retryTask;
        await lifecycle.DisposeAsync();
    }

    [Fact]
    public async Task NavigationWaitsForPendingFieldCommitAndItsSave()
    {
        var lifecycle = new BenefitFieldEditor.BenefitSaveLifecycle();
        lifecycle.SetPendingFieldCommit(true);
        var navigationTask = lifecycle.WaitForNavigationAsync();
        Assert.False(navigationTask.IsCompleted);

        var saveStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var completeSave = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var saveTask = lifecycle.SaveAsync(async _ =>
        {
            saveStarted.TrySetResult();
            await completeSave.Task;
        });
        await saveStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        lifecycle.SetPendingFieldCommit(false);

        Assert.False(navigationTask.IsCompleted);
        completeSave.TrySetResult();
        await saveTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(await navigationTask.WaitAsync(TimeSpan.FromSeconds(5)));
        await lifecycle.DisposeAsync();
    }

    [Fact]
    public async Task NavigationCanAbandonPendingDraftWithoutStartingSave()
    {
        var lifecycle = new BenefitFieldEditor.BenefitSaveLifecycle();
        lifecycle.SetPendingFieldCommit(true);

        var navigationTask = lifecycle.WaitForNavigationAsync();

        Assert.False(navigationTask.IsCompleted);

        lifecycle.SetPendingFieldCommit(false);

        Assert.True(await navigationTask.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(await lifecycle.WaitForNavigationAsync());
        await lifecycle.DisposeAsync();
    }
    [Fact]
    public async Task DisposalWaitsForCommittedSaveBeforeCancellingItsToken()
    {
        var lifecycle = new BenefitFieldEditor.BenefitSaveLifecycle();
        var saveStarted = new TaskCompletionSource<CancellationToken>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var completeSave = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var saveTask = lifecycle.SaveAsync(async token =>
        {
            saveStarted.TrySetResult(token);
            await completeSave.Task;
        });
        var saveToken = await saveStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var disposalTask = lifecycle.DisposeAsync().AsTask();

        Assert.False(disposalTask.IsCompleted);
        Assert.False(saveToken.IsCancellationRequested);
        completeSave.TrySetResult();
        await saveTask.WaitAsync(TimeSpan.FromSeconds(5));
        await disposalTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(saveToken.IsCancellationRequested);
    }

    [Fact]
    public async Task DisposalWaitsForPendingCommitToStartAndFinishItsSave()
    {
        var lifecycle = new BenefitFieldEditor.BenefitSaveLifecycle();
        lifecycle.SetPendingFieldCommit(true);
        var disposalTask = lifecycle.DisposeAsync().AsTask();

        var saveStarted = new TaskCompletionSource<CancellationToken>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var completeSave = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var saveTask = lifecycle.SaveAsync(async token =>
        {
            saveStarted.TrySetResult(token);
            await completeSave.Task;
        });
        var saveToken = await saveStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(disposalTask.IsCompleted);
        Assert.False(saveToken.IsCancellationRequested);
        lifecycle.SetPendingFieldCommit(false);
        completeSave.TrySetResult();
        await saveTask.WaitAsync(TimeSpan.FromSeconds(5));
        await disposalTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(saveToken.IsCancellationRequested);
    }

    [Fact]
    public async Task EditorUsesRegistryMetadataAndReturnsOnlyAllocatedCategories()
    {
        var (state, editor, products) = await CreateEditorAsync();
        var allocated = state.AddCategory("Synthetic allocated");
        var unallocated = state.AddCategory("Synthetic unallocated");
        state.ActiveQuote.SetAllocated("Accidental Death", allocated!.Id, true);

        var categories = editor.GetAllocatedCategories();
        var fields = editor.GetFields(allocated.Id);

        Assert.Equal([allocated], categories);
        Assert.Equal(
            products.Get("Accidental Death")!.Fields,
            fields.Select(field => field.Field));
        Assert.Equal(
            products.Get("Accidental Death")!.Fields[0].Choices,
            fields[0].Field.Choices);
        Assert.Equal(3, fields.Count);
        Assert.Empty(editor.GetFields(unallocated!.Id));
    }

    [Fact]
    public async Task UnknownAndWrongTypedWritesAreRejectedWithoutChangingStoredValues()
    {
        var (state, editor, _) = await CreateEditorAsync();
        var category = state.AddCategory("Synthetic category")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated("Accidental Death", category.Id, true);
        var benefit = Assert.IsType<AccidentalDeathCategory>(
            quote.Benefit("Accidental Death", category.Id));
        benefit.BenefitMultiple = 3.5m;

        Assert.False(editor.TryEdit(
            category.Id,
            "unknown_field",
            ProductFieldValue.FromText("Synthetic")).Succeeded);
        Assert.False(editor.TryEdit(
            category.Id,
            "benefit_multiple",
            ProductFieldValue.FromText("3")).Succeeded);

        Assert.Equal(3.5m, benefit.BenefitMultiple);
    }

    [Fact]
    public async Task EnabledWhenChangesImmediatelyAndRetainsStoredValueWhileDisabled()
    {
        var (state, editor, _) = await CreateEditorAsync();
        var category = state.AddCategory("Synthetic category")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated("Accidental Death", category.Id, true);
        var benefit = Assert.IsType<AccidentalDeathCategory>(
            quote.Benefit("Accidental Death", category.Id));
        benefit.BenefitMultiple = 3.5m;

        var coverChange = editor.TryEdit(
            category.Id,
            "cover_type",
            ProductFieldValue.FromText("Age Bands"));
        var disabledField = Assert.Single(
            editor.GetFields(category.Id),
            field => field.Field.Key == "benefit_multiple");
        var disabledWrite = editor.TryEdit(
            category.Id,
            "benefit_multiple",
            ProductFieldValue.FromNumber(4m));

        Assert.True(coverChange.Succeeded);
        Assert.False(disabledField.IsEnabled);
        Assert.False(disabledWrite.Succeeded);
        Assert.Equal(3.5m, benefit.BenefitMultiple);

        Assert.True(editor.TryEdit(
            category.Id,
            "cover_type",
            ProductFieldValue.FromText("Multiple")).Succeeded);
        var enabledField = Assert.Single(
            editor.GetFields(category.Id),
            field => field.Field.Key == "benefit_multiple");
        Assert.True(enabledField.IsEnabled);
        Assert.True(editor.TryEdit(
            category.Id,
            "benefit_multiple",
            ProductFieldValue.FromNumber(4m)).Succeeded);
        Assert.Equal(4m, benefit.BenefitMultiple);
    }

    [Fact]
    public async Task InvalidAndBlankNumericDraftsAreKeptForNonBlockingValidation()
    {
        var (state, editor, _) = await CreateEditorAsync();
        var category = state.AddCategory("Synthetic category")!;
        state.ActiveQuote.SetAllocated("Accidental Death", category.Id, true);
        var benefit = Assert.IsType<AccidentalDeathCategory>(
            state.ActiveQuote.Benefit("Accidental Death", category.Id));

        var outsideRange = editor.TryEdit(
            category.Id,
            "benefit_multiple",
            ProductFieldValue.FromNumber(6m));
        Assert.True(outsideRange.Succeeded);
        Assert.Equal("Must be between 0 and 5.", Assert.Single(outsideRange.Issues).Message);
        Assert.Equal(6m, benefit.BenefitMultiple);

        var blank = editor.TryEdit(category.Id, "benefit_multiple", null);
        Assert.True(blank.Succeeded);
        Assert.Equal("Required when cover type is Multiple.", Assert.Single(blank.Issues).Message);
        Assert.Null(benefit.BenefitMultiple);
    }

    [Fact]
    public async Task LockedAllocationsRemainEditableAndWritesStayInActiveQuoteAndCategory()
    {
        var (state, editor, _) = await CreateEditorAsync();
        var firstCategory = state.AddCategory("Synthetic first")!;
        var secondCategory = state.AddCategory("Synthetic second")!;
        var firstQuote = state.ActiveQuote;
        var firstBenefit = SetBenefit(firstQuote, firstCategory.Id, 2m);
        var otherBenefit = SetBenefit(firstQuote, secondCategory.Id, 3m);
        firstQuote.SetLocked("Accidental Death", firstCategory.Id, true);

        var secondQuote = state.AddQuote();
        var notAllocated = editor.TryEdit(
            firstCategory.Id,
            "benefit_multiple",
            ProductFieldValue.FromNumber(4m));
        var secondBenefit = SetBenefit(secondQuote, firstCategory.Id, 2m);
        secondQuote.SetLocked("Accidental Death", firstCategory.Id, true);
        var updated = editor.TryEdit(
            firstCategory.Id,
            "benefit_multiple",
            ProductFieldValue.FromNumber(4m));

        Assert.False(notAllocated.Succeeded);
        Assert.True(updated.Succeeded);
        Assert.Equal(2m, firstBenefit.BenefitMultiple);
        Assert.Equal(3m, otherBenefit.BenefitMultiple);
        Assert.Equal(4m, secondBenefit.BenefitMultiple);
        Assert.True(secondQuote.IsAllocated("Accidental Death", firstCategory.Id));
        Assert.True(secondQuote.IsLocked("Accidental Death", firstCategory.Id));
        Assert.True(firstQuote.IsAllocated("Accidental Death", firstCategory.Id));
        Assert.True(firstQuote.IsLocked("Accidental Death", firstCategory.Id));
    }

    [Fact]
    public async Task ScopedFactoryExposesFixedProductMethodsAndResolvesRegisteredProducts()
    {
        using var provider = await CreateApplicationProviderAsync();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var factory = services.GetRequiredService<BenefitFieldEditorFactory>();
        var state = services.GetRequiredService<AppState>();
        var products = services.GetRequiredService<ProductRegistry>();
        var category = state.AddCategory("Synthetic factory category")!;

        Assert.Same(factory, services.GetRequiredService<BenefitFieldEditorFactory>());
        var factoryMethods = typeof(BenefitFieldEditorFactory).GetMethods(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
        Assert.All(factoryMethods, method => Assert.Empty(method.GetParameters()));
        Assert.Equal(
            new[] { "CreateCi", "CreateEducation", "CreateFc", "CreateGip", "CreateGla", "CreateLsdb", "CreateScIncome", "CreateSpouseGla", "CreateTip" },
            factoryMethods.Select(method => method.Name).OrderBy(name => name, StringComparer.Ordinal));

        var productResolver = typeof(BenefitFieldEditorFactory).GetMethod(
            "CreateForRegisteredProduct",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var missingMetadataError = Assert.Throws<TargetInvocationException>(
            () => productResolver.Invoke(factory, new object?[] { "unregistered product" }));
        Assert.IsType<InvalidOperationException>(missingMetadataError.InnerException);
        Assert.Contains("not registered", missingMetadataError.InnerException!.Message, StringComparison.Ordinal);

        var fixedProducts = new (string ProductCode, Func<BenefitFieldEditor> Create)[]
        {
            ("Education", factory.CreateEducation),
            ("LSDB", factory.CreateLsdb),
            ("CI", factory.CreateCi),
            ("GLA", factory.CreateGla),
            ("FC", factory.CreateFc),
            ("Spouse - GLA", factory.CreateSpouseGla),
            ("Spouses & Children's Income Cover", factory.CreateScIncome),
            ("GIP", factory.CreateGip),
            ("TIP", factory.CreateTip)
        };
        foreach (var (productCode, createEditor) in fixedProducts)
        {
            state.ActiveQuote.SetAllocated(productCode, category.Id, true);
            var editor = createEditor();
            var product = products.Get(productCode)!;

            Assert.Equal(
                product.FieldsFor(state.ActiveQuote.VariantOf(productCode)),
                editor.GetFields(category.Id).Select(field => field.Field));
        }

        state.ActiveQuote.SetAllocated("Accidental Death", category.Id, true);
        var defaultEditor = services.GetRequiredService<BenefitFieldEditor>();
        Assert.Equal(
            products.Get("Accidental Death")!.Fields,
            defaultEditor.GetFields(category.Id).Select(field => field.Field));

        var missingProductRegistry = Assert.Throws<ArgumentException>(
            () => new ProductRegistry(products.Products.Where(product => product.Code != "Education")));
        Assert.Contains("exactly the products", missingProductRegistry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GipFactoryKeepsAllocatedCategoryAndQuoteEditsIsolated()
    {
        using var provider = await CreateApplicationProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var editor = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>().CreateGip();
        var first = state.AddCategory("Synthetic first")!;
        var second = state.AddCategory("Synthetic second")!;
        var originalQuote = state.ActiveQuote;
        originalQuote.SetAllocated("GIP", first.Id, true);

        Assert.Equal([first.Id], editor.GetAllocatedCategories().Select(category => category.Id));
        Assert.False(editor.TryEdit(second.Id, "cover_type", ProductFieldValue.FromText("Scaled")).Succeeded);
        Assert.False(editor.TryEdit(first.Id, "cover_type", ProductFieldValue.FromText("not a choice")).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "cover_type", ProductFieldValue.FromText("Scaled")).Succeeded);
        var firstBenefit = Assert.IsAssignableFrom<IProductRuleCategory>(originalQuote.Benefit("GIP", first.Id));

        var otherQuote = state.AddQuote();
        otherQuote.SetAllocated("GIP", second.Id, true);
        Assert.Equal([second.Id], editor.GetAllocatedCategories().Select(category => category.Id));
        Assert.False(editor.TryEdit(first.Id, "cover_type", ProductFieldValue.FromText("Flat")).Succeeded);
        Assert.True(editor.TryEdit(second.Id, "cover_type", ProductFieldValue.FromText("Flat")).Succeeded);
        Assert.True(firstBenefit.TryGetFieldValue("cover_type", out var originalValue));
        Assert.Equal(ProductFieldValue.FromText("Scaled"), originalValue);
    }

    [Fact]
    public async Task GlaAndFcFactoryEditorsPreserveNonVariantFieldsAndLockedEdits()
    {
        using var provider = await CreateApplicationProviderAsync();
        using var scope = provider.CreateScope();
        var state = scope.ServiceProvider.GetRequiredService<AppState>();
        var products = scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var factory = scope.ServiceProvider.GetRequiredService<BenefitFieldEditorFactory>();
        var category = state.AddCategory("Synthetic fixed product category")!;

        foreach (var productCode in new[] { "GLA", "FC" })
        {
            var quote = state.ActiveQuote;
            quote.SetAllocated(productCode, category.Id, true);
            quote.SetLocked(productCode, category.Id, true);
            var product = products.Get(productCode)!;
            var editor = productCode == "GLA" ? factory.CreateGla() : factory.CreateFc();
            var fields = editor.GetFields(category.Id);

            Assert.False(product.HasVariants());
            Assert.All(product.Fields, field => Assert.Null(field.Variants));
            Assert.Equal(product.Fields, fields.Select(field => field.Field));
            Assert.True(editor.TryEdit(
                category.Id,
                "pensioner_category",
                ProductFieldValue.FromBoolean(true)).Succeeded);
            Assert.True(quote.IsAllocated(productCode, category.Id));
            Assert.True(quote.IsLocked(productCode, category.Id));
            Assert.True(Assert.IsAssignableFrom<IProductRuleCategory>(
                quote.Benefit(productCode, category.Id)).TryGetFieldValue(
                    "pensioner_category",
                    out var value));
            Assert.Equal(ProductFieldValue.FromBoolean(true), value);

            quote.SetAllocated(productCode, category.Id, false);
        }
    }

    [Fact]
    public async Task EducationProjectionAndChoiceValidationFollowActiveQuoteVariant()
    {
        var (state, factory, products) = await CreateFactoryAsync();
        var category = state.AddCategory("Synthetic education category")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated("Education", category.Id, true);
        var product = Assert.IsType<Education>(products.Get("Education"));
        var editor = factory.CreateEducation();
        var eacCover = Assert.Single(
            product.FieldsFor(EducationVariants.Eac),
            field => field.Key == "cover_type");
        var guardianCover = Assert.Single(
            product.FieldsFor(EducationVariants.Guardian),
            field => field.Key == "cover_type");

        Assert.Equal(
            product.FieldsFor(EducationVariants.Eac),
            editor.GetFields(category.Id).Select(field => field.Field));
        Assert.Contains(
            editor.GetFields(category.Id),
            field => field.Field.Key == "benefit_multiple");
        Assert.Contains(
            editor.GetFields(category.Id),
            field => field.Field.Key == "maximum_cover");

        var eacChoices = eacCover.Choices!;
        var guardianChoices = guardianCover.Choices!;
        var guardianOnlyChoice = guardianChoices.First(
            choice => !eacChoices.Contains(choice, StringComparer.Ordinal));
        var benefit = Assert.IsAssignableFrom<IProductRuleCategory>(
            quote.Benefit("Education", category.Id));
        Assert.True(benefit.TryGetFieldValue("cover_type", out var previousValue));
        var rejected = editor.TryEdit(
            category.Id,
            "cover_type",
            ProductFieldValue.FromText(guardianOnlyChoice));

        Assert.False(rejected.Succeeded);
        Assert.True(benefit.TryGetFieldValue("cover_type", out var retainedValue));
        Assert.Equal(previousValue, retainedValue);

        quote.SetVariant("Education", EducationVariants.Guardian);
        var guardianFields = editor.GetFields(category.Id);
        Assert.Equal(
            product.FieldsFor(EducationVariants.Guardian),
            guardianFields.Select(field => field.Field));
        Assert.Single(guardianFields, field => field.Field.Key == "cover_type");
        Assert.DoesNotContain(
            guardianFields,
            field => field.Field.Key is "benefit_multiple" or "maximum_cover");
        Assert.Equal(guardianCover, Assert.Single(
            guardianFields,
            field => field.Field.Key == "cover_type").Field);
        Assert.Equal(
            guardianChoices,
            Assert.Single(guardianFields, field => field.Field.Key == "cover_type")
                .Field.Choices);

        Assert.True(editor.TryEdit(
            category.Id,
            "cover_type",
            ProductFieldValue.FromText(guardianChoices[0])).Succeeded);
        Assert.True(benefit.TryGetFieldValue("cover_type", out var updatedValue));
        Assert.Equal(ProductFieldValue.FromText(guardianChoices[0]), updatedValue);
    }

    [Fact]
    public async Task LsdbDuplicateKeysResolveToTheActiveVariantFieldSpec()
    {
        var (state, factory, products) = await CreateFactoryAsync();
        var category = state.AddCategory("Synthetic LSDB category")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated("LSDB", category.Id, true);
        var product = Assert.IsType<Lsdb>(products.Get("LSDB"));
        var editor = factory.CreateLsdb();

        var standaloneMultiple = Assert.Single(
            product.FieldsFor(LsdbVariants.Standalone),
            field => field.Key == "benefit_multiple");
        var standaloneAge = Assert.Single(
            product.FieldsFor(LsdbVariants.Standalone),
            field => field.Key == "deferred_retirement_age");
        var standaloneFields = editor.GetFields(category.Id);
        Assert.Same(
            standaloneMultiple,
            Assert.Single(standaloneFields, field => field.Field.Key == "benefit_multiple").Field);
        Assert.Same(
            standaloneAge,
            Assert.Single(standaloneFields, field => field.Field.Key == "deferred_retirement_age").Field);

        quote.SetVariant("LSDB", LsdbVariants.Accelerator);
        var acceleratorMultiple = Assert.Single(
            product.FieldsFor(LsdbVariants.Accelerator),
            field => field.Key == "benefit_multiple");
        var acceleratorAge = Assert.Single(
            product.FieldsFor(LsdbVariants.Accelerator),
            field => field.Key == "deferred_retirement_age");
        var acceleratorFields = editor.GetFields(category.Id);

        Assert.Same(
            acceleratorMultiple,
            Assert.Single(acceleratorFields, field => field.Field.Key == "benefit_multiple").Field);
        Assert.Same(
            acceleratorAge,
            Assert.Single(acceleratorFields, field => field.Field.Key == "deferred_retirement_age").Field);
        Assert.Equal(acceleratorMultiple.DefaultValue,
            Assert.Single(acceleratorFields, field => field.Field.Key == "benefit_multiple")
                .Field.DefaultValue);
        Assert.Equal(acceleratorAge.DefaultValue,
            Assert.Single(acceleratorFields, field => field.Field.Key == "deferred_retirement_age")
                .Field.DefaultValue);
    }

    [Fact]
    public async Task CiReinstatementChoicesAndWritesUseTheActiveVariantDefinition()
    {
        var (state, factory, products) = await CreateFactoryAsync();
        var category = state.AddCategory("Synthetic CI category")!;
        var quote = state.ActiveQuote;
        quote.SetAllocated("CI", category.Id, true);
        var product = Assert.IsType<Ci>(products.Get("CI"));
        var editor = factory.CreateCi();
        var standaloneField = Assert.Single(
            product.FieldsFor(CiVariants.Standalone),
            field => field.Key == "reinstatement_period");
        var acceleratorField = Assert.Single(
            product.FieldsFor(CiVariants.Accelerator),
            field => field.Key == "reinstatement_period");
        var acceleratorOnlyChoice = acceleratorField.Choices!.First(
            choice => !standaloneField.Choices!.Contains(choice, StringComparer.Ordinal));
        var categoryData = Assert.IsAssignableFrom<IProductRuleCategory>(
            quote.Benefit("CI", category.Id));
        Assert.True(categoryData.TryGetFieldValue("reinstatement_period", out var previousValue));
        Assert.True(editor.TryEdit(
            category.Id,
            "reinstatement_of_gla_cover",
            ProductFieldValue.FromBoolean(true)).Succeeded);

        var rejected = editor.TryEdit(
            category.Id,
            "reinstatement_period",
            ProductFieldValue.FromText(acceleratorOnlyChoice));
        Assert.False(rejected.Succeeded);
        Assert.True(categoryData.TryGetFieldValue("reinstatement_period", out var retainedValue));
        Assert.Equal(previousValue, retainedValue);

        quote.SetVariant("CI", CiVariants.Accelerator);
        var fields = editor.GetFields(category.Id);
        var activeField = Assert.Single(
            fields,
            field => field.Field.Key == "reinstatement_period").Field;
        Assert.Same(acceleratorField, activeField);
        Assert.Equal(acceleratorField.Choices, activeField.Choices);
        Assert.True(editor.TryEdit(
            category.Id,
            "reinstatement_period",
            ProductFieldValue.FromText(acceleratorOnlyChoice)).Succeeded);

        quote.SetVariant("CI", CiVariants.Standalone);
        Assert.Same(
            standaloneField,
            Assert.Single(
                editor.GetFields(category.Id),
                field => field.Field.Key == "reinstatement_period").Field);
        Assert.Equal(standaloneField.Choices,
            Assert.Single(
                editor.GetFields(category.Id),
                field => field.Field.Key == "reinstatement_period").Field.Choices);
        Assert.True(editor.TryEdit(
            category.Id,
            "reinstatement_period",
            ProductFieldValue.FromText(standaloneField.Choices![0])).Succeeded);
    }

    [Fact]
    public async Task EditorVariantProjectionAndEditsFollowTheActiveQuoteOnly()
    {
        var (state, factory, products) = await CreateFactoryAsync();
        var category = state.AddCategory("Synthetic quote variant category")!;
        var firstQuote = state.ActiveQuote;
        firstQuote.SetAllocated("Education", category.Id, true);
        var firstEditor = factory.CreateEducation();
        var product = Assert.IsType<Education>(products.Get("Education"));
        var eacCover = Assert.Single(
            product.FieldsFor(EducationVariants.Eac),
            field => field.Key == "cover_type");

        var secondQuote = state.AddQuote();
        secondQuote.SetAllocated("Education", category.Id, true);
        secondQuote.SetVariant("Education", EducationVariants.Guardian);
        var guardianCover = Assert.Single(
            product.FieldsFor(EducationVariants.Guardian),
            field => field.Key == "cover_type");
        var guardianChoice = guardianCover.Choices![0];

        Assert.Same(
            guardianCover,
            Assert.Single(
                firstEditor.GetFields(category.Id),
                field => field.Field.Key == "cover_type").Field);
        Assert.True(firstEditor.TryEdit(
            category.Id,
            "cover_type",
            ProductFieldValue.FromText(guardianChoice)).Succeeded);
        Assert.True(Assert.IsAssignableFrom<IProductRuleCategory>(
            secondQuote.Benefit("Education", category.Id)).TryGetFieldValue(
                "cover_type",
                out var secondValue));
        Assert.Equal(ProductFieldValue.FromText(guardianChoice), secondValue);

        state.SetActive(0);
        Assert.Same(
            eacCover,
            Assert.Single(
                firstEditor.GetFields(category.Id),
                field => field.Field.Key == "cover_type").Field);
        Assert.True(Assert.IsAssignableFrom<IProductRuleCategory>(
            firstQuote.Benefit("Education", category.Id)).TryGetFieldValue(
                "cover_type",
                out var firstValue));
        Assert.NotEqual(secondValue, firstValue);
        Assert.True(firstEditor.TryEdit(
            category.Id,
            "cover_type",
            ProductFieldValue.FromText(eacCover.Choices![0])).Succeeded);
        Assert.True(Assert.IsAssignableFrom<IProductRuleCategory>(
            secondQuote.Benefit("Education", category.Id)).TryGetFieldValue(
                "cover_type",
                out var unchangedSecondValue));
        Assert.Equal(secondValue, unchangedSecondValue);
    }

    private static async Task<(
        AppState State,
        BenefitFieldEditor Editor,
        ProductRegistry Products)> CreateEditorAsync()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection()
            .AddLocalProducts(references)
            .BuildServiceProvider();
        var products = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(products);
        return (state, new BenefitFieldEditor(state, products), products);
    }

    private static async Task<(AppState State, BenefitFieldEditorFactory Factory, ProductRegistry Products)>
        CreateFactoryAsync()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection()
            .AddLocalProducts(references)
            .BuildServiceProvider();
        var products = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(products);
        return (
            state,
            new BenefitFieldEditorFactory(state, products),
            products);
    }

    private static async Task<ServiceProvider> CreateApplicationProviderAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static AccidentalDeathCategory SetBenefit(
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
