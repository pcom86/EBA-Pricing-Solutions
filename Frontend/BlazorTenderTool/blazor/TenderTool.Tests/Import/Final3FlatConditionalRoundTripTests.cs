#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Import;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Import;

public sealed class Final3FlatConditionalRoundTripTests
{
    [Fact]
    public async Task DisabledFlatValuesSurviveSaveAndExportExceptLockedMultiples()
    {
        using var provider = await CreateProductProviderAsync();
        var products = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(products);
        var category = state.AddCategory("FINAL-3 synthetic")!;
        var quote = state.ActiveQuote;
        quote.SetVariant("LSDB", "standalone");
        quote.SetVariant("CI", "standalone");

        var multipleCases = new[]
        {
            ("GLA", (string?)null),
            ("LSDB", "standalone"),
            ("CI", "standalone"),
            ("Spouse - GLA", (string?)null),
            ("Spouse - LSDB", (string?)null),
            ("Terminal Illness Cover", (string?)null),
            ("Accidental Death", (string?)null),
            ("Accidental Disability", (string?)null),
            ("Dismemberment", (string?)null)
        };
        foreach (var (code, variant) in multipleCases)
        {
            quote.SetAllocated(code, category.Id, true);
            MakeMultipleInactive(products.Get(code)!, variant, Benefit(quote, code, category.Id));
        }

        SetDeferredAge(products, quote, category.Id, "GLA");
        SetDeferredAge(products, quote, category.Id, "Spouse - GLA");
        SetDeferredAge(products, quote, category.Id, "Spouses & Children's Income Cover");
        SetConversionAndCtc(products, quote, category.Id, "GLA");
        SetConversionAndCtc(products, quote, category.Id, "Spouse - GLA");
        SetLsdbInstallment(products, quote, category.Id);
        SetCiDependencies(products, quote, category.Id);
        SetFamilyCoverValues(products, quote, category.Id);

        var ctcCategory = state.AddCategory("CTC blank")!;
        foreach (var code in new[] { "GLA", "Spouse - GLA" })
        {
            quote.SetAllocated(code, ctcCategory.Id, true);
            var benefit = Benefit(quote, code, ctcCategory.Id);
            benefit.SetFieldValue("include_conversion_option", ProductFieldValue.FromBoolean(false));
            benefit.SetFieldValue("include_cover_to_continue", ProductFieldValue.FromBoolean(true));
            benefit.SetFieldValue("ctc_definition", ProductFieldValue.FromText(""));
            Assert.DoesNotContain(
                products.Get(code)!.ValidateFields(benefit, ctcCategory.Id.Value),
                issue => issue.Field == "ctc_definition");
        }

        var inMemoryCells = CtrCatinputWriter.Write(state, quote, products);
        var persistence = new StatePersistence(products);
        var reopened = await persistence.LoadStateBytesAsync(
            await persistence.SaveStateBytesAsync(state));
        var reopenedQuote = reopened.ActiveQuote;
        var cells = CtrCatinputWriter.Write(reopened, reopenedQuote, products);

        foreach (var (code, variant) in multipleCases)
        {
            var restored = Benefit(reopenedQuote, code, category.Id);
            Assert.Equal(
                7.25m,
                restored.TryGetFieldValue("benefit_multiple", out var value)
                    ? value?.NumberValue
                    : null);
            Assert.Null(FlatCell(cells, code, variant, "benefit_multiple"));
            Assert.Null(FlatCell(inMemoryCells, code, variant, "benefit_multiple"));
        }

        AssertFlatValue(cells, "GLA", null, "deferred_retirement_age", 99L);
        foreach (var code in new[] { "Spouse - GLA", "Spouses & Children's Income Cover" })
        {
            Assert.Equal(
                99L,
                Benefit(reopenedQuote, code, category.Id)
                    .TryGetFieldValue("deferred_retirement_age", out var value)
                    ? value?.IntegerValue
                    : null);
            AssertNoFlatMapping(code, "deferred_retirement_age");
        }
        AssertFlatValue(cells, "GLA", null, "ctc_definition", "Synergy 1 yr payout");
        AssertFlatValue(cells, "Spouse - GLA", null, "ctc_definition", "Synergy 1 yr payout");
        AssertFlatValue(cells, "LSDB", "standalone", "lsdb_installment_period", "60");
        AssertFlatValue(cells, "CI", "standalone", "include_conversion_option", "Yes");
        AssertFlatValue(cells, "CI", "standalone", "reinstatement_period", "60 days");

        foreach (var code in new[] { "GLA", "Spouse - GLA" })
        {
            var blankBenefit = Benefit(reopenedQuote, code, ctcCategory.Id);
            Assert.Equal(
                "",
                blankBenefit.TryGetFieldValue("ctc_definition", out var value)
                    ? value?.TextValue
                    : null);
            Assert.Equal(
                "Other disability",
                FlatCell(cells, code, null, "ctc_definition", CtrCatinputLayout.CatRow0 + 2)?.TextValue);
        }

        foreach (var (key, value) in FamilyCoverValues)
        {
            AssertFlatValue(cells, "FC", null, key, value);
        }
    }

    private static readonly (string Key, decimal Value)[] FamilyCoverValues =
    [
        ("insured_spouse", 53210m),
        ("child_14_plus", 41234m),
        ("child_6_13", 32109m),
        ("child_2_5", 12345m),
        ("child_under_2", 11234m),
        ("child_stillborn", 10123m)
    ];

    private static async Task<ServiceProvider> CreateProductProviderAsync()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        return new ServiceCollection()
            .AddLocalProducts(references)
            .BuildServiceProvider(validateScopes: true);
    }

    private static void MakeMultipleInactive(
        Product product,
        string? variant,
        IProductRuleCategory benefit)
    {
        var fields = product.FieldsFor(variant);
        var coverType = fields.Single(field => field.Key == "cover_type");
        var multiple = fields.Single(field => field.Key == "benefit_multiple");
        Assert.Contains("Multiple", coverType.Choices!);
        benefit.SetFieldValue("cover_type", ProductFieldValue.FromText("Multiple"));
        benefit.SetFieldValue("benefit_multiple", ProductFieldValue.FromNumber(7.25m));
        var inactiveCoverType = coverType.Choices!.First(choice => choice != "Multiple");
        benefit.SetFieldValue("cover_type", ProductFieldValue.FromText(inactiveCoverType));
        Assert.False(multiple.IsEnabled(benefit));
    }

    private static void SetDeferredAge(
        ProductRegistry products,
        Quote quote,
        CategoryId categoryId,
        string code)
    {
        quote.SetAllocated(code, categoryId, true);
        var benefit = Benefit(quote, code, categoryId);
        benefit.SetFieldValue("deferred_retirals", ProductFieldValue.FromBoolean(true));
        benefit.SetFieldValue("deferred_retirement_age", ProductFieldValue.FromInteger(99));
        benefit.SetFieldValue("deferred_retirals", ProductFieldValue.FromBoolean(false));
        Assert.False(
            products.Get(code)!.Fields.Single(field => field.Key == "deferred_retirement_age")
                .IsEnabled(benefit));
    }

    private static void SetConversionAndCtc(
        ProductRegistry products,
        Quote quote,
        CategoryId categoryId,
        string code)
    {
        quote.SetAllocated(code, categoryId, true);
        var benefit = Benefit(quote, code, categoryId);
        var product = products.Get(code)!;
        var ctcSpec = product.Fields.Single(field => field.Key == "ctc_definition");
        var oldValue = benefit.TryGetFieldValue("ctc_definition", out var old)
            ? old?.TextValue
            : null;
        var value = ctcSpec.Choices!.First(choice => choice != oldValue);
        benefit.SetFieldValue("include_conversion_option", ProductFieldValue.FromBoolean(true));
        benefit.SetFieldValue("include_cover_to_continue", ProductFieldValue.FromBoolean(true));
        benefit.SetFieldValue("ctc_definition", ProductFieldValue.FromText(value));
        benefit.SetFieldValue("include_conversion_option", ProductFieldValue.FromBoolean(false));
        Assert.False(ctcSpec.IsEnabled(benefit));
    }

    private static void SetLsdbInstallment(
        ProductRegistry products,
        Quote quote,
        CategoryId categoryId)
    {
        quote.SetAllocated("LSDB", categoryId, true);
        var benefit = Benefit(quote, "LSDB", categoryId);
        var period = products.Get("LSDB")!.FieldsFor("standalone")
            .Single(field => field.Key == "lsdb_installment_period");
        var value = period.Choices!.First(choice => choice != "40");
        benefit.SetFieldValue("include_installments", ProductFieldValue.FromBoolean(true));
        benefit.SetFieldValue("lsdb_installment_period", ProductFieldValue.FromText(value));
        benefit.SetFieldValue("include_installments", ProductFieldValue.FromBoolean(false));
        Assert.False(period.IsEnabled(benefit));
    }

    private static void SetCiDependencies(
        ProductRegistry products,
        Quote quote,
        CategoryId categoryId)
    {
        quote.SetAllocated("CI", categoryId, true);
        var benefit = Benefit(quote, "CI", categoryId);
        var product = products.Get("CI")!;
        var fields = product.FieldsFor("standalone");
        var option = fields.Single(field => field.Key == "product_option");
        var conversion = fields.Single(field => field.Key == "include_conversion_option");
        var restrictedOption = option.Choices!.First(choice =>
        {
            benefit.SetFieldValue("product_option", ProductFieldValue.FromText(choice));
            return !conversion.IsEnabled(benefit);
        });
        var enabledOption = option.Choices!.First(choice =>
        {
            benefit.SetFieldValue("product_option", ProductFieldValue.FromText(choice));
            return conversion.IsEnabled(benefit);
        });
        benefit.SetFieldValue("product_option", ProductFieldValue.FromText(enabledOption));
        benefit.SetFieldValue("include_conversion_option", ProductFieldValue.FromBoolean(true));
        benefit.SetFieldValue("product_option", ProductFieldValue.FromText(restrictedOption));

        var period = fields.Single(field => field.Key == "reinstatement_period");
        var periodValue = period.Choices!.First(choice => choice != "30 days");
        benefit.SetFieldValue("reinstatement_of_gla_cover", ProductFieldValue.FromBoolean(true));
        benefit.SetFieldValue("reinstatement_period", ProductFieldValue.FromText(periodValue));
        benefit.SetFieldValue("reinstatement_of_gla_cover", ProductFieldValue.FromBoolean(false));

        Assert.False(conversion.IsEnabled(benefit));
        Assert.False(period.IsEnabled(benefit));
    }

    private static void SetFamilyCoverValues(
        ProductRegistry products,
        Quote quote,
        CategoryId categoryId)
    {
        quote.SetAllocated("FC", categoryId, true);
        var benefit = Benefit(quote, "FC", categoryId);
        benefit.SetFieldValue(
            "family_unit",
            ProductFieldValue.FromText("Member, Spouse & Child"));
        foreach (var (key, value) in FamilyCoverValues)
        {
            benefit.SetFieldValue(key, ProductFieldValue.FromNumber(value));
        }
        benefit.SetFieldValue("family_unit", ProductFieldValue.FromText("Member & Child"));
        var fields = products.Get("FC")!.Fields;
        Assert.False(fields.Single(field => field.Key == "insured_spouse").IsEnabled(benefit));
    }

    private static IProductRuleCategory Benefit(Quote quote, string code, CategoryId categoryId) =>
        Assert.IsAssignableFrom<IProductRuleCategory>(quote.Benefit(code, categoryId));

    private static void AssertFlatValue(
        IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> cells,
        string code,
        string? variant,
        string field,
        string expected)
    {
        Assert.Equal(expected, FlatCell(cells, code, variant, field)?.TextValue);
    }

    private static void AssertFlatValue(
        IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> cells,
        string code,
        string? variant,
        string field,
        long expected)
    {
        Assert.Equal(expected, FlatCell(cells, code, variant, field)?.IntegerValue);
    }

    private static void AssertFlatValue(
        IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> cells,
        string code,
        string? variant,
        string field,
        decimal expected)
    {
        Assert.Equal(expected, FlatCell(cells, code, variant, field)?.NumberValue);
    }

    private static void AssertNoFlatMapping(string code, string field)
    {
        var mapped = CtrFieldValues.BlockMap().Any(block =>
            block.Value.Code == code
            && CtrCatinputLayout.Row3.TryGetValue(block.Key, out var label)
            && CtrFieldValues.AttrFor(label) == field);
        Assert.False(mapped, $"{code}.{field} unexpectedly has a CTR field mapping.");
    }

    private static CtrCellValue? FlatCell(
        IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> cells,
        string code,
        string? variant,
        string field,
        int row = CtrCatinputLayout.CatRow0 + 1)
    {
        var column = CtrFieldValues.BlockMap().Single(block =>
            block.Value.Code == code
            && block.Value.Variant == variant
            && CtrCatinputLayout.Row3.TryGetValue(block.Key, out var label)
            && CtrFieldValues.AttrFor(label) == field).Key;
        return CtrExportTestData.Cell(cells, row, column);
    }
}
