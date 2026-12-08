#nullable enable

using System.Globalization;
using System.Numerics;

namespace TenderTool.Domain.Rules;

public sealed class FieldDefaults
{
    private readonly IFieldDefaults _fieldDefaults;

    public FieldDefaults(IFieldDefaults fieldDefaults)
    {
        ArgumentNullException.ThrowIfNull(fieldDefaults);
        _fieldDefaults = fieldDefaults;
    }

    public FieldDefaultValue? Default(
        string? productCode,
        string? fieldKey,
        string? variantKey = null)
    {
        if (productCode is null || fieldKey is null)
        {
            return null;
        }

        var match = _fieldDefaults.GetDefaults().FirstOrDefault(row =>
            row.ProductCode == productCode
            && row.FieldKey == fieldKey
            && (variantKey is null
                ? row.VariantKey is null
                : row.VariantKey == variantKey));

        return match is null ? null : Coerce(match.DefaultValue, match.ValueType);
    }

    private static FieldDefaultValue Coerce(
        string? value,
        string? valueType)
    {
        if (valueType == "num")
        {
            var number = ParsePythonFloat(value);
            if (double.IsNaN(number))
            {
                throw new ArgumentException(
                    "cannot convert float NaN to integer",
                    nameof(value));
            }

            if (double.IsInfinity(number))
            {
                throw new OverflowException(
                    "cannot convert float infinity to integer");
            }

            return Math.Truncate(number) == number
                ? FieldDefaultValue.FromInteger(new BigInteger(number))
                : FieldDefaultValue.FromNumber(number);
        }

        if (valueType == "bool")
        {
            var normalized = (value ?? "None").Trim().ToLowerInvariant();
            return FieldDefaultValue.FromBoolean(
                normalized is "yes" or "true" or "y" or "1");
        }

        return FieldDefaultValue.FromText(value);
    }

    private static double ParsePythonFloat(string? value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var trimmed = value.Trim();
        var special = trimmed.ToLowerInvariant();
        if (special is "inf" or "+inf" or "infinity" or "+infinity")
        {
            return double.PositiveInfinity;
        }

        if (special is "-inf" or "-infinity")
        {
            return double.NegativeInfinity;
        }

        if (special is "nan" or "+nan" or "-nan")
        {
            return double.NaN;
        }

        if (double.TryParse(
            NormalizeNumericUnderscores(trimmed),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var result))
        {
            return result;
        }

        throw new ArgumentException(
            $"could not convert string to float: '{value}'",
            nameof(value));
    }

    private static string NormalizeNumericUnderscores(string value)
    {
        var normalized = new System.Text.StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '_'
                && index > 0
                && index + 1 < value.Length
                && char.IsAsciiDigit(value[index - 1])
                && char.IsAsciiDigit(value[index + 1]))
            {
                continue;
            }

            normalized.Append(value[index]);
        }

        return normalized.ToString();
    }
}
