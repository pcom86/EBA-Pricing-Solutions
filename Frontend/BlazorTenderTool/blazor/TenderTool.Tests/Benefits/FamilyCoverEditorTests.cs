#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Application.Import;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Schemes;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Benefits;

public sealed class FamilyCoverEditorTests
{
    private static readonly string[] FieldKeys =
    [
        "pensioner_category", "deferred_retirals", "deferred_retirement_age", "nra",
        "maximum_no_of_spouses", "include_cover_to_continue", "paid_up_benefits",
        "death_paid_up_benefits", "lsdb_paid_up_benefits",
        "death_and_lsdb_paid_up_benefits", "family_unit", "primary_insured_person",
        "insured_spouse", "child_14_plus", "child_6_13", "child_2_5",
        "child_under_2", "child_stillborn", "parents_cover"
    ];

    private static readonly string[] BooleanFieldKeys =
    [
        "pensioner_category", "deferred_retirals", "include_cover_to_continue",
        "paid_up_benefits", "death_paid_up_benefits", "lsdb_paid_up_benefits",
        "death_and_lsdb_paid_up_benefits"
    ];

    private static readonly string[] ChildFieldKeys =
    [
        "child_14_plus", "child_6_13", "child_2_5", "child_under_2", "child_stillborn"
    ];

    private static readonly string[] DependentBenefitKeys =
        ["insured_spouse", .. ChildFieldKeys];

    [Fact]
    public async Task ScopedEditorUsesFixedFcMetadataAndTypedDefaults()
    {
        await using var fixture = await EditorFixture.CreateAsync();
        using var secondScope = fixture.Provider.CreateScope();
        var editor = fixture.Scope.ServiceProvider
            .GetRequiredService<BenefitFieldEditor.FamilyCoverEditor>();
        var secondEditor = secondScope.ServiceProvider
            .GetRequiredService<BenefitFieldEditor.FamilyCoverEditor>();
        var genericEditor = fixture.Scope.ServiceProvider.GetRequiredService<BenefitFieldEditor>();
        var products = fixture.Scope.ServiceProvider.GetRequiredService<ProductRegistry>();
        var product = products.Get("FC")!;
        var category = fixture.State.AddCategory("Allocated")!;
        fixture.State.ActiveQuote.SetAllocated("FC", category.Id, true);
        var fields = editor.GetFields(category.Id);

        Assert.NotSame(editor, secondEditor);
        Assert.NotSame(editor, genericEditor);
        Assert.Empty(secondEditor.GetAllocatedCategories());
        Assert.Equal("Family Cover", product.Name);
        Assert.Equal(product.Fields, fields.Select(field => field.Field));
        Assert.Equal(FieldKeys, fields.Select(field => field.Field.Key));
        Assert.Equal(19, fields.Count);
        Assert.Equal(Enumerable.Range(55, 11).Select(value => value.ToString()).Append("Custom"),
            product.Fields.Single(field => field.Key == "nra").Choices);
        Assert.Equal(Enumerable.Range(60, 40).Select(value => value.ToString()),
            product.Fields.Single(field => field.Key == "deferred_retirement_age").Choices);
        Assert.Equal(["1", "2"],
            product.Fields.Single(field => field.Key == "maximum_no_of_spouses").Choices);
        Assert.All(BooleanFieldKeys, key =>
        {
            Assert.Equal("bool", product.Fields.Single(field => field.Key == key).Kind);
            Assert.Equal(ProductFieldValueKind.Boolean, Field(editor, category.Id, key)!.Value.Kind);
            Assert.False(Field(editor, category.Id, key)!.Value.BooleanValue);
        });
        Assert.Equal(65m, Field(editor, category.Id, "nra")!.Value.NumberValue);
        Assert.Equal(70, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);
        Assert.Equal(1, Field(editor, category.Id, "maximum_no_of_spouses")!.Value.IntegerValue);
        Assert.Equal("Member, Spouse & Child",
            Field(editor, category.Id, "family_unit")!.Value.TextValue);
        Assert.Equal(40000m, Field(editor, category.Id, "primary_insured_person")!.Value.NumberValue);
    }

    [Fact]
    public async Task NonMemberFamilyUnitsRetainBenefitsButMemberOnlyClearsThem()
    {
        await using var fixture = await EditorFixture.CreateAsync();
        var (category, editor) = fixture.AllocatedCategory();
        Assert.True(editor.TryEdit(category.Id, "insured_spouse",
            ProductFieldValue.FromNumber(12345m)).Succeeded);
        foreach (var key in ChildFieldKeys)
            Assert.True(editor.TryEdit(category.Id, key, ProductFieldValue.FromNumber(2345m)).Succeeded);

        foreach (var (familyUnit, spouseEnabled, childrenEnabled) in new[]
        {
            ("Member & Spouse", true, false),
            ("Member & Child", false, true),
            ("Member, Spouse & Child", true, true)
        })
        {
            Assert.True(editor.TryEdit(category.Id, "family_unit",
                ProductFieldValue.FromText(familyUnit)).Succeeded);
            Assert.Equal(spouseEnabled, Enabled(editor, category.Id, "insured_spouse"));
            Assert.All(ChildFieldKeys, key =>
                Assert.Equal(childrenEnabled, Enabled(editor, category.Id, key)));
            Assert.Equal(12345m, Field(editor, category.Id, "insured_spouse")!.Value.NumberValue);
            Assert.All(ChildFieldKeys, key =>
                Assert.Equal(2345m, Field(editor, category.Id, key)!.Value.NumberValue));
        }

        Assert.True(editor.TryEdit(category.Id, "family_unit",
            ProductFieldValue.FromText("Member")).Succeeded);
        Assert.Null(Field(editor, category.Id, "insured_spouse"));
        Assert.All(ChildFieldKeys, key =>
            Assert.Null(Field(editor, category.Id, key)));
        Assert.False(editor.TryEdit(category.Id, "insured_spouse",
            ProductFieldValue.FromNumber(1m)).Succeeded);
        Assert.All(ChildFieldKeys, key =>
            Assert.False(editor.TryEdit(category.Id, key, ProductFieldValue.FromNumber(1m)).Succeeded));
    }

    [Fact]
    public async Task DeferredAgeAndNraChoiceKeepPythonMutationSemantics()
    {
        await using var fixture = await EditorFixture.CreateAsync();
        var (category, editor) = fixture.AllocatedCategory();
        Assert.False(Enabled(editor, category.Id, "deferred_retirement_age"));
        Assert.False(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(60)).Succeeded);
        Assert.Equal(70, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);

        Assert.True(editor.TryEdit(category.Id, "deferred_retirals",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        var belowNra = editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(60));
        Assert.True(belowNra.Succeeded);
        Assert.Contains(belowNra.Issues, issue => issue.Field == "deferred_retirement_age");
        Assert.Equal(60, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);
        Assert.False(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(59)).Succeeded);

        Assert.True(editor.TryEdit(category.Id, "nra",
            ProductFieldValue.FromText("Custom")).Succeeded);
        Assert.Equal(ProductFieldValueKind.Text, Field(editor, category.Id, "nra")!.Value.Kind);
        Assert.True(editor.TryEdit(category.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(60)).Succeeded);
        Assert.DoesNotContain(editor.GetValidationIssues(category.Id),
            issue => issue.Field == "deferred_retirement_age");
        Assert.True(editor.TryEdit(category.Id, "deferred_retirals",
            ProductFieldValue.FromBoolean(false)).Succeeded);
        Assert.False(Enabled(editor, category.Id, "deferred_retirement_age"));
        Assert.Equal(60, Field(editor, category.Id, "deferred_retirement_age")!.Value.IntegerValue);
    }

    [Fact]
    public async Task InvalidChoicesTypesAndUnavailableWritesDoNotMutate()
    {
        await using var fixture = await EditorFixture.CreateAsync();
        var (category, editor) = fixture.AllocatedCategory();
        var unallocated = fixture.State.AddCategory("Unallocated")!;
        var originalFamily = Field(editor, category.Id, "family_unit")!.Value.TextValue;

        Assert.False(editor.TryEdit(category.Id, "family_unit",
            ProductFieldValue.FromText("Unsupported")).Succeeded);
        Assert.False(editor.TryEdit(category.Id, "maximum_no_of_spouses",
            ProductFieldValue.FromInteger(3)).Succeeded);
        Assert.False(editor.TryEdit(category.Id, "nra",
            ProductFieldValue.FromText("54")).Succeeded);
        Assert.False(editor.TryEdit(category.Id, "pensioner_category",
            ProductFieldValue.FromText("true")).Succeeded);
        Assert.False(editor.TryEdit(category.Id, "primary_insured_person",
            ProductFieldValue.FromText("50000")).Succeeded);
        Assert.False(editor.TryEdit(category.Id, "unknown_field",
            ProductFieldValue.FromText("value")).Succeeded);
        Assert.False(editor.TryEdit(unallocated.Id, "family_unit",
            ProductFieldValue.FromText("Member")).Succeeded);
        Assert.Equal(originalFamily, Field(editor, category.Id, "family_unit")!.Value.TextValue);
        Assert.Equal(1, Field(editor, category.Id, "maximum_no_of_spouses")!.Value.IntegerValue);
        Assert.Equal(65m, Field(editor, category.Id, "nra")!.Value.NumberValue);

        Assert.True(editor.TryEdit(category.Id, "family_unit",
            ProductFieldValue.FromText("Member")).Succeeded);
        Assert.False(editor.TryEdit(category.Id, "insured_spouse",
            ProductFieldValue.FromNumber(1000m)).Succeeded);
        Assert.Null(Field(editor, category.Id, "insured_spouse"));
    }

    [Fact]
    public async Task RangeInvalidAmountsRemainStoredAndExposeIssues()
    {
        await using var fixture = await EditorFixture.CreateAsync();
        var (category, editor) = fixture.AllocatedCategory();
        var invalidAmounts = new (string Key, decimal Value)[]
        {
            ("primary_insured_person", 100001m),
            ("primary_insured_person", 5000m),
            ("insured_spouse", 0m),
            ("child_14_plus", 0m),
            ("child_14_plus", 100001m),
            ("child_6_13", 0m),
            ("child_6_13", 50001m),
            ("child_2_5", 0m),
            ("child_2_5", 20001m),
            ("child_under_2", 0m),
            ("child_under_2", 20001m),
            ("child_stillborn", 0m),
            ("child_stillborn", 20001m),
            ("parents_cover", 12001m)
        };

        foreach (var (key, value) in invalidAmounts)
        {
            var edit = editor.TryEdit(category.Id, key, ProductFieldValue.FromNumber(value));
            Assert.True(edit.Succeeded);
            Assert.Contains(edit.Issues, issue => issue.Field == key);
            Assert.Equal(value, Field(editor, category.Id, key)!.Value.NumberValue);
        }

        var parentsZero = editor.TryEdit(category.Id, "parents_cover",
            ProductFieldValue.FromNumber(0m));
        Assert.True(parentsZero.Succeeded);
        Assert.DoesNotContain(parentsZero.Issues, issue => issue.Field == "parents_cover");
    }

    [Fact]
    public async Task ActiveQuoteAndCategoryIsolationKeepsLockedAllocationsEditable()
    {
        await using var fixture = await EditorFixture.CreateAsync();
        var state = fixture.State;
        var editor = fixture.Editor;
        var first = state.AddCategory("Alpha")!;
        var second = state.AddCategory("Beta")!;
        state.ActiveQuote.SetAllocated("FC", first.Id, true);
        state.ActiveQuote.SetLocked("FC", first.Id, true);
        Assert.True(editor.TryEdit(first.Id, "pensioner_category",
            ProductFieldValue.FromBoolean(true)).Succeeded);

        var secondQuote = state.AddQuote();
        secondQuote.SetAllocated("FC", second.Id, true);
        Assert.True(editor.TryEdit(second.Id, "family_unit",
            ProductFieldValue.FromText("Member & Child")).Succeeded);
        Assert.Equal([second], editor.GetAllocatedCategories());
        Assert.False(editor.TryEdit(first.Id, "family_unit",
            ProductFieldValue.FromText("Member")).Succeeded);
        state.SetActive(0);
        Assert.Equal([first], editor.GetAllocatedCategories());
        Assert.True(editor.TryEdit(first.Id, "family_unit",
            ProductFieldValue.FromText("Member & Spouse")).Succeeded);
        Assert.True(state.ActiveQuote.IsAllocated("FC", first.Id));
        Assert.True(state.ActiveQuote.IsLocked("FC", first.Id));
        state.SetActive(1);
        Assert.Equal("Member & Child", Field(editor, second.Id, "family_unit")!.Value.TextValue);
        state.SetActive(0);
        Assert.True(Field(editor, first.Id, "pensioner_category")!.Value.BooleanValue);
        Assert.Equal("Member & Spouse", Field(editor, first.Id, "family_unit")!.Value.TextValue);
    }

    [Fact]
    public async Task SqliteRecoveryPreservesFcQuotesAndUnrelatedTenderState()
    {
        await using var fixture = await EditorFixture.CreateAsync();
        var state = fixture.State;
        var editor = fixture.Editor;
        var products = fixture.Products;
        var first = state.AddCategory("Alpha")!;
        state.ActiveQuote.SetAllocated("FC", first.Id, true);
        state.ActiveQuote.SetLocked("FC", first.Id, true);
        state.ActiveQuote.SetAllocated("Accidental Death", first.Id, true);
        Assert.True(fixture.Scope.ServiceProvider.GetRequiredService<BenefitFieldEditor>()
            .TryEdit(first.Id, "maximum_cover", ProductFieldValue.FromNumber(123456m)).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "insured_spouse",
            ProductFieldValue.FromNumber(9000m)).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "child_14_plus",
            ProductFieldValue.FromNumber(4000m)).Succeeded);
        foreach (var key in ChildFieldKeys.Where(key => key != "child_14_plus"))
            Assert.True(editor.TryEdit(first.Id, key,
                ProductFieldValue.FromNumber(4000m)).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "family_unit",
            ProductFieldValue.FromText("Member")).Succeeded);
        Assert.False(Enabled(editor, first.Id, "insured_spouse"));
        Assert.False(Enabled(editor, first.Id, "child_14_plus"));
        Assert.True(editor.TryEdit(first.Id, "deferred_retirals",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "deferred_retirement_age",
            ProductFieldValue.FromInteger(75)).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "deferred_retirals",
            ProductFieldValue.FromBoolean(false)).Succeeded);
        Assert.True(editor.TryEdit(first.Id, "nra",
            ProductFieldValue.FromText("Custom")).Succeeded);
        state.ActiveQuote.SetScheme(new Scheme { Details = new SchemeDetails { SchemeName = "Synthetic scheme" } });
        state.ActiveQuote.PremiumRefund.LossesCarriedForward = "Synthetic premium refund";
        state.Summary["fixture"] = "synthetic";

        var second = state.AddCategory("Beta")!;
        var secondQuote = state.AddQuote();
        secondQuote.SetAllocated("FC", second.Id, true);
        Assert.True(editor.TryEdit(second.Id, "pensioner_category",
            ProductFieldValue.FromBoolean(true)).Succeeded);
        Assert.True(editor.TryEdit(second.Id, "family_unit",
            ProductFieldValue.FromText("Member & Child")).Succeeded);
        Assert.True(editor.TryEdit(second.Id, "child_14_plus",
            ProductFieldValue.FromNumber(12345m)).Succeeded);
        state.SetActive(1);
        await fixture.Autosave.SaveAsync();
        var saved = fixture.Autosave.Current!;
        await fixture.Autosave.ReleaseAsync();

        var recovered = new AppState(products);
        var recovery = new LocalAutosaveSession(recovered, fixture.Repository);
        await recovery.RecoverAsync(saved);
        Assert.Equal(1, recovered.ActiveIndex);
        Assert.Equal("synthetic", recovered.Summary["fixture"]?.GetValue<string>());
        Assert.Equal("Synthetic scheme", recovered.Quotes[0].Scheme.Details.SchemeName);
        Assert.Equal("Synthetic premium refund",
            recovered.Quotes[0].PremiumRefund.LossesCarriedForward);
        Assert.True(recovered.Quotes[0].IsLocked("FC", first.Id));
        Assert.Equal(123456m, Assert.IsType<AccidentalDeathCategory>(
            recovered.Quotes[0].Benefit("Accidental Death", first.Id)).MaximumCover);
        var firstBenefit = Assert.IsType<FcCategory>(recovered.Quotes[0].Benefit("FC", first.Id));
        var secondBenefit = Assert.IsType<FcCategory>(recovered.Quotes[1].Benefit("FC", second.Id));
        Assert.Equal("Custom", firstBenefit.NraText);
        Assert.Equal(75, firstBenefit.DeferredRetirementAge);
        Assert.Null(firstBenefit.InsuredSpouse);
        Assert.All(ChildFieldKeys, key =>
        {
            Assert.True(firstBenefit.TryGetFieldValue(key, out var value));
            Assert.Null(value);
        });
        Assert.Equal("Member & Child", secondBenefit.FamilyUnit);
        Assert.True(secondBenefit.PensionerCategory);
        Assert.Equal(12345m, secondBenefit.Child14Plus);
        var cells = CtrCatinputWriter.Write(recovered, recovered.Quotes[0], products);
        Assert.All(DependentBenefitKeys, field =>
            Assert.True(FlatValue(cells, field) is null or 0m));
        await recovery.ReleaseAsync();
    }

    [Fact]
    public async Task LegacyMemberOnlyStateCannotRestoreDependentBenefits()
    {
        await using var fixture = await EditorFixture.CreateAsync();
        var (category, editor) = fixture.AllocatedCategory();
        Assert.True(editor.TryEdit(category.Id, "family_unit",
            ProductFieldValue.FromText("Member")).Succeeded);
        var persistence = new StatePersistence(fixture.Products);
        var root = System.Text.Json.Nodes.JsonNode.Parse(
            persistence.SaveStateJson(fixture.State))!.AsObject();
        var productCategory = root["payload"]!["quotes"]![0]!["product_categories"]!
            .AsArray()
            .Single(document =>
                document!["product_code"]!.GetValue<string>() == "FC")!
            .AsObject();
        var fields = productCategory["fields"]!.AsArray();
        foreach (var key in DependentBenefitKeys)
        {
            fields.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["key"] = key,
                ["kind"] = "number",
                ["number_value"] = 4000
            });
        }

        var restored = persistence.LoadStateJson(root.ToJsonString());
        var benefit = Assert.IsType<FcCategory>(
            restored.ActiveQuote.Benefit("FC", category.Id));
        Assert.Null(benefit.InsuredSpouse);
        Assert.All(ChildFieldKeys, key =>
        {
            Assert.True(benefit.TryGetFieldValue(key, out var value));
            Assert.Null(value);
        });
        var cells = CtrCatinputWriter.Write(restored, restored.ActiveQuote, fixture.Products);
        Assert.All(DependentBenefitKeys, field =>
            Assert.True(FlatValue(cells, field) is null or 0m));
    }

    private static decimal? FlatValue(
        IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> cells,
        string field)
    {
        var column = CtrFieldValues.BlockMap().Single(block =>
            block.Value.Code == "FC"
            && CtrCatinputLayout.Row3.TryGetValue(block.Key, out var label)
            && CtrFieldValues.AttrFor(label) == field).Key;
        var value = cells[(CtrCatinputLayout.CatRow0 + 1, column)];
        return value?.NumberValue ?? value?.IntegerValue;
    }

    [Fact]
    public async Task PendingDraftSaveFailureBlocksNavigationUntilRetry()
    {
        await using var fixture = await EditorFixture.CreateAsync();
        var (category, editor) = fixture.AllocatedCategory();
        var lifecycle = new BenefitFieldEditor.BenefitSaveLifecycle();
        fixture.Repository.RejectWrites = true;
        var commits = 0;
        lifecycle.SetPendingFieldCommit(true);
        var mayNavigate = await lifecycle.WaitForNavigationAsync(async () =>
        {
            commits++;
            try
            {
                Assert.True(editor.TryEdit(category.Id, "primary_insured_person",
                    ProductFieldValue.FromNumber(54321m)).Succeeded);
                await lifecycle.SaveAsync(_ => fixture.Autosave.SaveAsync());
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
        Assert.Equal(54321m, Field(editor, category.Id, "primary_insured_person")!.Value.NumberValue);
        fixture.Repository.RejectWrites = false;
        await lifecycle.SaveAsync(_ => fixture.Autosave.SaveAsync());
        Assert.True(await lifecycle.WaitForNavigationAsync());
        Assert.Equal(1, commits);
        var recovered = await fixture.RecoverAsync();
        Assert.Equal(54321m, Assert.IsType<FcCategory>(
            recovered.ActiveQuote.Benefit("FC", category.Id)).PrimaryInsuredPerson);
        await lifecycle.DisposeAsync();
    }

    private static ProductFieldValue? Field(
        BenefitFieldEditor.FamilyCoverEditor editor,
        CategoryId categoryId,
        string key) =>
        editor.GetFields(categoryId).Single(field => field.Field.Key == key).Value;

    private static bool Enabled(
        BenefitFieldEditor.FamilyCoverEditor editor,
        CategoryId categoryId,
        string key) =>
        editor.GetFields(categoryId).Single(field => field.Field.Key == key).IsEnabled;

    private sealed class EditorFixture : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;

        private EditorFixture(
            ServiceProvider provider,
            IServiceScope scope,
            AppState state,
            ProductRegistry products,
            BenefitFieldEditor.FamilyCoverEditor editor,
            AutosaveTestDatabase database,
            ProgressFileTestRepository repository,
            LocalAutosaveSession autosave)
        {
            _provider = provider;
            Scope = scope;
            State = state;
            Products = products;
            Editor = editor;
            Database = database;
            Repository = repository;
            Autosave = autosave;
        }

        public ServiceProvider Provider => _provider;
        public IServiceScope Scope { get; }
        public AppState State { get; }
        public ProductRegistry Products { get; }
        public BenefitFieldEditor.FamilyCoverEditor Editor { get; }
        public AutosaveTestDatabase Database { get; }
        public ProgressFileTestRepository Repository { get; }
        public LocalAutosaveSession Autosave { get; }

        public static async Task<EditorFixture> CreateAsync()
        {
            var provider = new ServiceCollection()
                .AddTenderToolApplication()
                .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync())
                .BuildServiceProvider(validateScopes: true);
            var scope = provider.CreateScope();
            var services = scope.ServiceProvider;
            var state = services.GetRequiredService<AppState>();
            var products = services.GetRequiredService<ProductRegistry>();
            var editor = services.GetRequiredService<BenefitFieldEditor.FamilyCoverEditor>();
            var database = await AutosaveTestDatabase.CreateAsync();
            var sqlite = new SqliteAutosaveRepository(
                database, new StatePersistence(products), database.Options, database.Clock);
            var repository = new ProgressFileTestRepository(sqlite);
            var autosave = new LocalAutosaveSession(state, repository);
            await autosave.SaveAsync();
            return new EditorFixture(
                provider, scope, state, products, editor, database, repository, autosave);
        }

        public (Category Category, BenefitFieldEditor.FamilyCoverEditor Editor) AllocatedCategory()
        {
            var category = State.AddCategory("Allocated")!;
            State.ActiveQuote.SetAllocated("FC", category.Id, true);
            return (category, Editor);
        }

        public async Task<AppState> RecoverAsync()
        {
            var saved = Autosave.Current!;
            await Autosave.ReleaseAsync();
            var recovered = new AppState(Products);
            var recovery = new LocalAutosaveSession(recovered, Repository);
            await recovery.RecoverAsync(saved);
            await recovery.ReleaseAsync();
            return recovered;
        }

        public async ValueTask DisposeAsync()
        {
            await Autosave.ReleaseAsync();
            await Database.DisposeAsync();
            Scope.Dispose();
            _provider.Dispose();
        }
    }
}
