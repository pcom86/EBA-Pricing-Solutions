#nullable enable

using System.Globalization;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Products;

public sealed class AccidentalDeathCategory : IProductRuleCategory
{
    public string CategoryName { get; set; } = "";
    public string CoverType { get; set; } = "Multiple";
    public decimal? BenefitMultiple { get; set; }
    public decimal? MaximumCover { get; set; }

    public bool HasVariantField => false;

    public string? Variant
    {
        get => null;
        set { }
    }

    public bool HasField(string key) =>
        key is "category_name" or "cover_type" or "benefit_multiple" or "maximum_cover";

    public void SetFieldValue(string key, ProductFieldValue? value)
    {
        switch (key)
        {
            case "category_name":
                CategoryName = value is null ? "" : PythonString(value);
                break;
            case "cover_type":
                CoverType = value?.Kind == ProductFieldValueKind.Text
                    ? value.Value.TextValue ?? ""
                    : value is null ? "" : PythonString(value);
                break;
            case "benefit_multiple":
                BenefitMultiple = ToDecimal(value);
                break;
            case "maximum_cover":
                MaximumCover = ToDecimal(value);
                break;
        }
    }

    public bool TryGetFieldValue(string key, out ProductFieldValue? value)
    {
        switch (key)
        {
            case "category_name":
                value = ProductFieldValue.FromText(CategoryName);
                return true;
            case "cover_type":
                value = ProductFieldValue.FromText(CoverType);
                return true;
            case "benefit_multiple":
                value = BenefitMultiple is { } multiple
                    ? ProductFieldValue.FromNumber(multiple)
                    : null;
                return true;
            case "maximum_cover":
                value = MaximumCover is { } maximum
                    ? ProductFieldValue.FromNumber(maximum)
                    : null;
                return true;
            default:
                value = null;
                return false;
        }
    }

    internal static decimal? ToDecimal(ProductFieldValue? value)
    {
        if (value is null)
        {
            return null;
        }

        var fieldValue = value.Value;
        return fieldValue.Kind switch
        {
            ProductFieldValueKind.Boolean =>
                fieldValue.BooleanValue is { } boolean ? boolean ? 1m : 0m : null,
            ProductFieldValueKind.Integer =>
                fieldValue.IntegerValue is { } integer ? integer : null,
            ProductFieldValueKind.Number => fieldValue.NumberValue,
            ProductFieldValueKind.Text => ParseNumber(fieldValue.TextValue),
            _ => null
        };
    }

    private static decimal? ParseNumber(string? text)
    {
        var parsed = Coerce.AsNum(text, asInt: false);
        return parsed switch
        {
            null => null,
            double number => checked((decimal)number),
            _ => throw new InvalidOperationException(
                "Numeric coercion returned an unexpected value type.")
        };
    }

    internal static string PythonString(ProductFieldValue? value)
    {
        if (value is null)
        {
            return "None";
        }

        var fieldValue = value.Value;
        return fieldValue.Kind switch
        {
            ProductFieldValueKind.Boolean =>
                fieldValue.BooleanValue is { } boolean
                    ? boolean ? "True" : "False"
                    : "None",
            ProductFieldValueKind.Integer =>
                fieldValue.IntegerValue?.ToString(CultureInfo.InvariantCulture) ?? "None",
            ProductFieldValueKind.Number => PythonNumberString(fieldValue.NumberValue),
            ProductFieldValueKind.Text => fieldValue.TextValue ?? "None",
            _ => "None"
        };
    }

    private static string PythonNumberString(decimal? value)
    {
        if (value is null)
        {
            return "None";
        }

        var text = ((double)value.Value).ToString("R", CultureInfo.InvariantCulture);
        var exponentMarker = text.IndexOfAny(['E', 'e']);
        if (exponentMarker >= 0)
        {
            var mantissa = text[..exponentMarker];
            var exponent = int.Parse(
                text[(exponentMarker + 1)..],
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture);
            var sign = exponent >= 0 ? "+" : "-";
            return $"{mantissa}e{sign}{Math.Abs(exponent).ToString("D2", CultureInfo.InvariantCulture)}";
        }

        return text.Contains('.') ? text : $"{text}.0";
    }

    internal static bool IsTruthy(ProductFieldValue? value)
    {
        if (value is null)
        {
            return false;
        }

        var fieldValue = value.Value;
        return fieldValue.Kind switch
        {
            ProductFieldValueKind.Boolean => fieldValue.BooleanValue == true,
            ProductFieldValueKind.Integer => fieldValue.IntegerValue is not null
                and not 0,
            ProductFieldValueKind.Number => fieldValue.NumberValue is not null
                and not 0,
            ProductFieldValueKind.Text => !string.IsNullOrEmpty(fieldValue.TextValue),
            _ => false
        };
    }
}
