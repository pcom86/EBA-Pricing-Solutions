#nullable enable

using TenderTool.Domain.Categories;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Infrastructure.Persistence;

internal sealed class StateProductMapper
{
    private readonly ProductRegistry? _products;

    public StateProductMapper(ProductRegistry? products)
    {
        _products = products;
    }

    public List<StateDocument.ProductCategoryDocument> ToDocuments(Quote quote)
    {
        if (quote.ProductBenefits.Count == 0)
        {
            return [];
        }

        var products = RequireProducts();
        var result = new List<StateDocument.ProductCategoryDocument>();
        foreach (var (productCode, categories) in quote.ProductBenefits)
        {
            var product = products.Get(productCode)
                ?? throw new InvalidDataException(
                    $"state_persistence: product '{productCode}' is not registered.");
            foreach (var (categoryId, category) in categories)
            {
                result.Add(new StateDocument.ProductCategoryDocument
                {
                    ProductCode = productCode,
                    CategoryId = categoryId.Value,
                    Variant = category.Variant,
                    Fields = ReadFields(product, category)
                });
            }
        }

        return result;
    }

    public void Restore(
        Quote quote,
        IEnumerable<StateDocument.ProductCategoryDocument> categories)
    {
        foreach (var document in categories)
        {
            var product = RequireProducts().Get(document.ProductCode)
                ?? throw new InvalidDataException(
                    $"state_persistence: product '{document.ProductCode}' is not registered.");
            var category = product.NewFor(document.Variant);
            category.Variant = document.Variant;
            foreach (var field in document.Fields)
            {
                if (document.ProductCode == "GLA" && field.Key == "include_waiver")
                {
                    continue;
                }

                category.SetFieldValue(field.Key, ToValue(field));
            }

            quote.SetBenefit(
                document.ProductCode,
                new CategoryId(document.CategoryId),
                category);
        }
    }

    private ProductRegistry RequireProducts() =>
        _products ?? throw new InvalidDataException(
            "state_persistence: product categories require a product registry.");

    private static List<StateDocument.ProductFieldValueDocument> ReadFields(
        Product product,
        IProductCategoryData category)
    {
        var fields = new List<StateDocument.ProductFieldValueDocument>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in new[] { Product.NameSpec }.Concat(product.Fields))
        {
            if (!seen.Add(field.Key))
            {
                continue;
            }

            if (category is IProductRuleCategory ruleCategory
                && ruleCategory.TryGetFieldValue(field.Key, out var value))
            {
                fields.Add(ToDocument(field.Key, value));
            }
            else if (category is ExtendedFamilyCategory extendedFamily
                && field.Key == Product.NameSpec.Key)
            {
                fields.Add(ToDocument(
                    field.Key,
                    ProductFieldValue.FromText(extendedFamily.CategoryName)));
            }
        }

        return fields;
    }

    private static StateDocument.ProductFieldValueDocument ToDocument(
        string key,
        ProductFieldValue? value)
    {
        if (value is null)
        {
            return new StateDocument.ProductFieldValueDocument { Key = key };
        }

        var field = value.Value;
        return new StateDocument.ProductFieldValueDocument
        {
            Key = key,
            Kind = field.Kind,
            BooleanValue = field.BooleanValue,
            IntegerValue = field.IntegerValue,
            NumberValue = field.NumberValue,
            TextValue = field.TextValue
        };
    }

    private static ProductFieldValue? ToValue(
        StateDocument.ProductFieldValueDocument document) =>
        document.Kind switch
        {
            null => null,
            ProductFieldValueKind.Boolean when document.BooleanValue is { } value =>
                ProductFieldValue.FromBoolean(value),
            ProductFieldValueKind.Integer when document.IntegerValue is { } value =>
                ProductFieldValue.FromInteger(value),
            ProductFieldValueKind.Number when document.NumberValue is { } value =>
                ProductFieldValue.FromNumber(value),
            ProductFieldValueKind.Text =>
                ProductFieldValue.FromText(document.TextValue),
            _ => throw new InvalidDataException(
                $"state_persistence: product field '{document.Key}' has an invalid value.")
        };
}
