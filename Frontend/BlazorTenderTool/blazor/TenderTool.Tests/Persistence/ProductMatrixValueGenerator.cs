#nullable enable

using System.Globalization;
using TenderTool.Domain.Products;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Persistence;

internal static class ProductMatrixValueGenerator
{
    public static bool Populate(Product product, string? variant, FieldSpec target, IProductCategoryData category,
        out string result)
    {
        if (target.Key == Product.NameSpec.Key)
        {
            var property = category.GetType().GetProperty("CategoryName");
            if (property?.PropertyType != typeof(string) || !category.HasField(target.Key))
            {
                result = "Category name is not readable and writable.";
                return false;
            }
            var name = $"Synthetic {product.Code} {property.GetValue(category)}";
            category.SetFieldValue(target.Key, ProductFieldValue.FromText(name));
            result = name;
            return Equals(property.GetValue(category), name);
        }
        if (category is not IProductRuleCategory data)
        {
            result = "Category does not expose field values.";
            return false;
        }
        if (!data.TryGetFieldValue(target.Key, out var initial))
        {
            result = "Field is absent from category.";
            return false;
        }
        if (!Enable(product, variant, target, data))
        {
            result = "Could not activate conditional field.";
            return false;
        }
        foreach (var candidate in Candidates(target))
        {
            data.SetFieldValue(target.Key, candidate);
            if (!data.TryGetFieldValue(target.Key, out var actual) || actual is null
                || actual == initial && target.Choices?.Count != 1)
                continue;
            if (product.ValidateFields(data, 0).Any(issue =>
                    issue.Field == target.Key && issue.Severity == ValidationSeverity.Error))
                continue;
            result = Describe(category, target);
            return true;
        }
        result = "No distinct candidate passed the product field validator.";
        return false;
    }

    public static string Describe(IProductCategoryData category, FieldSpec field)
    {
        if (field.Key == Product.NameSpec.Key)
            return (string)category.GetType().GetProperty("CategoryName")!.GetValue(category)!;
        if (category is not IProductRuleCategory data
            || !data.TryGetFieldValue(field.Key, out var value) || value is null)
            throw new InvalidOperationException($"Cannot read field '{field.Key}'.");
        return value.Value.Kind switch
        {
            ProductFieldValueKind.Boolean => value.Value.BooleanValue!.Value.ToString(),
            ProductFieldValueKind.Integer => value.Value.IntegerValue!.Value.ToString(CultureInfo.InvariantCulture),
            ProductFieldValueKind.Number => value.Value.NumberValue!.Value.ToString(CultureInfo.InvariantCulture),
            ProductFieldValueKind.Text => value.Value.TextValue ?? "",
            _ => throw new InvalidOperationException($"Unknown value type for '{field.Key}'.")
        };
    }

    public static bool Disable(Product product, string? variant, FieldSpec target, IProductCategoryData category)
    {
        if (category is not IProductRuleCategory data) return false;
        foreach (var control in product.FieldsFor(variant).Where(field => field.Key != target.Key))
        {
            if (!data.TryGetFieldValue(control.Key, out var before)) continue;
            foreach (var value in Candidates(control))
            {
                data.SetFieldValue(control.Key, value);
                if (!target.IsEnabled(data) || !target.IsRevealed(data)) return true;
            }
            data.SetFieldValue(control.Key, before);
        }
        return false;
    }

    private static bool Enable(Product product, string? variant, FieldSpec target, IProductRuleCategory data)
    {
        if (target.IsEnabled(data) && target.IsRevealed(data)) return true;
        foreach (var control in product.FieldsFor(variant).Where(field => field.Key != target.Key))
        {
            if (!data.TryGetFieldValue(control.Key, out var before)) continue;
            foreach (var value in Candidates(control))
            {
                data.SetFieldValue(control.Key, value);
                if (target.IsEnabled(data) && target.IsRevealed(data)) return true;
            }
            data.SetFieldValue(control.Key, before);
        }
        return false;
    }

    private static IEnumerable<ProductFieldValue> Candidates(FieldSpec field)
    {
        if (field.Choices is { Count: > 0 } choices)
        {
            foreach (var choice in choices.Reverse())
                yield return Choice(field, choice);
            yield break;
        }
        switch (field.Kind)
        {
            case "bool":
                yield return ProductFieldValue.FromBoolean(true);
                yield return ProductFieldValue.FromBoolean(false);
                break;
            case "num" when field.NumType == "int":
                foreach (var value in new long[] { 65, 2, 1, 0 })
                    yield return ProductFieldValue.FromInteger(value);
                break;
            case "num":
                foreach (var value in new decimal[] { 1.25m, 2m, 1m, 5000m, 10000m, 0m })
                    yield return ProductFieldValue.FromNumber(value);
                break;
            case "text":
                yield return ProductFieldValue.FromText($"Synthetic {field.Key}");
                break;
        }
    }

    private static ProductFieldValue Choice(FieldSpec field, string choice)
    {
        if (field.Kind == "num" && field.NumType == "int"
            && long.TryParse(choice, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
            return ProductFieldValue.FromInteger(integer);
        if (field.Kind == "num" && decimal.TryParse(choice, NumberStyles.Number,
                CultureInfo.InvariantCulture, out var number))
            return ProductFieldValue.FromNumber(number);
        return ProductFieldValue.FromText(choice);
    }
}
