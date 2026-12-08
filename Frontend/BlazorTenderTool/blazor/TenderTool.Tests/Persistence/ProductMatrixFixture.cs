#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;
using TenderTool.Domain.Validation;
using TenderTool.Application.Schemes.Import;
using TenderTool.Tests.Schemes;

namespace TenderTool.Tests.Persistence;

internal static class ProductMatrixFixture
{
    public static (AppState State, string Value) Create(
        ProductRegistry registry, Product product, string? variant, FieldSpec field, int allocationCount)
    {
        var state = new AppState(registry);
        var references = SchemeReferenceSnapshotFixture.CreateValidSnapshot();
        Assert.True(SchemeReferenceSnapshotValidator.Validate(references).IsValid);
        var options = references.Options;
        var quoteType = options.QuoteType[0];
        state.ActiveQuote.SetScheme(new Scheme
        {
            Details = new SchemeDetails
            {
                SchemeName = "Synthetic matrix", QuoteType = quoteType, QuoteGroup = options.QuoteGroup[0],
                QuoteNumber = int.Parse(options.QuoteNumber[1]), Broker = "Synthetic broker",
                Intermediary = options.Intermediary[0], Branch = options.Branch[0],
                Doer = references.DoerCheckerAssignments.Single(item => item.QuoteType == quoteType && item.Role == "Doer").Name,
                Checker = references.DoerCheckerAssignments.Single(item => item.QuoteType == quoteType && item.Role == "Checker").Name,
                CommencementDate = new DateOnly(2026, 1, 1), CalculationDate = new DateOnly(2026, 1, 1)
            },
            Commission = new CommissionSettings { ScaleCountry = options.CommissionScale[0] },
            Fees = new FeeSettings { PremiumFrequency = options.PremiumFrequency[0], Structure = options.FeeStructure[0] },
            Rating = new RatingSelections
            {
                RatingRegion = options.Region[0], PrimaryIndustry = options.PrimaryIndustry[0],
                SecondaryIndustry = references.SecondaryIndustries[0].Value, SalaryDefinition = options.SalaryDefinition[0]
            }
        });
        var categories = new[] { state.AddCategory("Synthetic A")!.Id, state.AddCategory("Synthetic B")!.Id };
        var quote = state.ActiveQuote;
        if (!ProductAvailability.ProductAvailable(quote, product.Code)
            || !ProductAvailability.VariantAvailable(quote, product.Code, variant))
        {
            quote.SetAllocated("GLA", categories[0], true);
            quote.Benefit("GLA", categories[0])!.SetFieldValue(
                Product.NameSpec.Key, ProductFieldValue.FromText("Synthetic GLA prerequisite"));
        }
        quote.SetVariant(product.Code, variant);
        var value = "";
        for (var index = 0; index < Math.Max(1, allocationCount); index++)
        {
            quote.SetAllocated(product.Code, categories[index], true);
            var category = quote.Benefit(product.Code, categories[index])!;
            category.SetFieldValue(Product.NameSpec.Key, ProductFieldValue.FromText($"Synthetic category {index}"));
            var key = $"{product.Code} | {variant ?? "(plain)"} | {field.Key} | {Shape(allocationCount)}";
            Assert.True(ProductMatrixValueGenerator.Populate(product, variant, field, category, out var generated),
                $"{key}: {generated}");
            var errors = ResolveDependentErrors(product, variant, field, category, index);
            Assert.True(errors.Length == 0,
                $"{key}: invalid category: {string.Join("; ", errors.Select(issue => $"{issue.Field}: {issue.Message}"))}");
            Assert.Equal(generated, ProductMatrixValueGenerator.Describe(category, field));
            Assert.True(field.IsEnabled(category) && field.IsRevealed(category), $"{key}: field became inactive.");
            value = generated;
        }
        if (allocationCount == 0) quote.SetAllocated(product.Code, categories[0], false);
        Assert.Empty(ProductAvailability.ValidateProductDependencies(quote));
        Assert.DoesNotContain(Validation.ValidateScheme(quote.Scheme), issue => issue.Severity == ValidationSeverity.Error);
        Assert.DoesNotContain(Validation.ValidateCategories(state.Categories), issue => issue.Severity == ValidationSeverity.Error);
        foreach (var selected in quote.Selection!.Selected())
        foreach (var id in quote.CategoryState.AllocatedCategoriesFor(selected.Code))
        {
            var errors = selected.ValidateFields(quote.Benefit(selected.Code, id), id.Value)
                .Where(issue => issue.Severity == ValidationSeverity.Error).ToArray();
            Assert.True(errors.Length == 0,
                $"{product.Code} | {variant ?? "(plain)"} | {field.Key} | {Shape(allocationCount)}: " +
                $"invalid {selected.Code}: {string.Join("; ", errors.Select(issue => $"{issue.Field}: {issue.Message}"))}");
        }
        var allocated = quote.CategoryState.AllocatedCategoriesFor(product.Code)
            .Select(id => quote.Benefit(product.Code, id)).ToArray();
        var names = allocated.Select(category =>
            ProductMatrixValueGenerator.Describe(category!, Product.NameSpec)).ToArray();
        Assert.All(names, name => Assert.False(string.IsNullOrWhiteSpace(name)));
        Assert.Equal(names.Length, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        state.AddQuote();
        state.SetActive(0);
        return (state, value);
    }

    private static ValidationIssue[] ResolveDependentErrors(Product product, string? variant, FieldSpec target,
        IProductCategoryData category, int index)
    {
        for (var attempt = 0; attempt < product.Fields.Count; attempt++)
        {
            var errors = product.ValidateFields(category, index)
                .Where(issue => issue.Severity == ValidationSeverity.Error).ToArray();
            if (errors.Length == 0) return errors;
            var changed = false;
            foreach (var error in errors)
            {
                var dependent = product.FieldsFor(variant).FirstOrDefault(field =>
                    field.Key == error.Field && field.Key != target.Key);
                if (dependent is not null
                    && ProductMatrixValueGenerator.Populate(product, variant, dependent, category, out _))
                    changed = true;
            }
            if (!changed) return errors;
        }
        return product.ValidateFields(category, index)
            .Where(issue => issue.Severity == ValidationSeverity.Error).ToArray();
    }

    public static string Shape(int count) => count switch
    {
        0 => "Zero",
        1 => "OneCategory",
        2 => "TwoCategories",
        _ => throw new ArgumentOutOfRangeException(nameof(count))
    };
}
