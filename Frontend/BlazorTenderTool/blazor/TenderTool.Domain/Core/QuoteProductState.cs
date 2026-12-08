#nullable enable

using TenderTool.Domain.Categories;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Products;

namespace TenderTool.Domain.Core;

public sealed class QuoteProductState
{
    public QuoteProductState(ProductRegistry? products)
    {
        Products = products;
        Selection = products is null
            ? null
            : TenderTool.Domain.Core.Selection.AllOff(products);
    }

    public ProductRegistry? Products { get; }

    public Selection? Selection { get; }

    public PremiumRefund PremiumRefund { get; set; } = new();

    public Dictionary<string, string> SchemeCodes { get; } =
        new(StringComparer.Ordinal);

    public Dictionary<string, string?> PreferredVariants { get; } =
        new(StringComparer.Ordinal);

    public Dictionary<string, Dictionary<CategoryId, IProductCategoryData>> Benefits { get; } =
        new(StringComparer.Ordinal);

    public QuoteProductState Copy()
    {
        var copy = new QuoteProductState(Products)
        {
            PremiumRefund = PremiumRefund with
            {
                Applies = new Dictionary<string, bool>(
                    PremiumRefund.Applies,
                    StringComparer.Ordinal)
            }
        };

        foreach (var (productCode, schemeCode) in SchemeCodes)
        {
            copy.SchemeCodes.Add(productCode, schemeCode);
        }

        foreach (var (productCode, variant) in PreferredVariants)
        {
            copy.PreferredVariants.Add(productCode, variant);
        }

        if (Selection is { } sourceSelection
            && copy.Selection is { } copiedSelection)
        {
            foreach (var (productCode, variant) in sourceSelection.State)
            {
                copiedSelection.State[productCode] = variant;
            }
        }

        foreach (var (productCode, benefits) in Benefits)
        {
            var product = Products?.Get(productCode)
                ?? throw new InvalidOperationException(
                    $"Cannot copy product category data for unregistered product '{productCode}'.");
            var copiedBenefits =
                new Dictionary<CategoryId, IProductCategoryData>();
            copy.Benefits.Add(productCode, copiedBenefits);
            foreach (var (categoryId, benefit) in benefits)
            {
                copiedBenefits.Add(
                    categoryId,
                    CopyBenefit(product, benefit));
            }
        }

        return copy;
    }

    internal static IProductCategoryData CopyBenefit(
        Product product,
        IProductCategoryData benefit)
    {
        if (benefit is ExtendedFamilyCategory extendedFamily)
        {
            return new ExtendedFamilyCategory
            {
                CategoryName = extendedFamily.CategoryName
            };
        }

        if (benefit is not IProductRuleCategory source
            || product.New() is not IProductRuleCategory copy)
        {
            throw new InvalidOperationException(
                $"Product '{product.Code}' does not expose copyable category field values.");
        }

        foreach (var field in new[] { Product.NameSpec }.Concat(product.Fields))
        {
            if (source.TryGetFieldValue(field.Key, out var value)
                && copy.HasField(field.Key))
            {
                copy.SetFieldValue(field.Key, value);
            }
        }

        if (copy.HasVariantField)
        {
            copy.Variant = benefit.Variant;
        }

        return copy;
    }

    internal static void PreserveDestinationName(
        IProductCategoryData copy,
        IProductCategoryData? destination,
        string categoryName)
    {
        var existingName = destination switch
        {
            ExtendedFamilyCategory extended => extended.CategoryName,
            IProductRuleCategory rule when rule.TryGetFieldValue("category_name", out var value) => value?.TextValue,
            _ => null
        };
        if (copy.HasField("category_name"))
        {
            copy.SetFieldValue("category_name", ProductFieldValue.FromText(
                string.IsNullOrEmpty(existingName) ? categoryName : existingName));
        }
    }
}
