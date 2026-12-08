#nullable enable

using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using TenderTool.Domain.MasterData;

namespace TenderTool.Domain.Rules;

public sealed class CategoryMasterData
{
    private const string UnknownOptionGroupMessage =
        "Check DropdownOptions sheet in tender_tool_category_master.xlsx.";
    private readonly ICategoryReferenceData _referenceData;

    public CategoryMasterData(ICategoryReferenceData referenceData)
    {
        ArgumentNullException.ThrowIfNull(referenceData);
        _referenceData = referenceData;
    }

    public List<CategoryFieldReference> FieldsFor(
        string productCode,
        string? variant = null) =>
        _referenceData.GetFields()
            .Where(field =>
                field.ProductCode == productCode
                && (variant is null
                    || string.IsNullOrEmpty(field.Variant)
                    || field.Variant == variant))
            .Select(field =>
                field.FieldKey == "nra" && field.Kind == "num"
                    ? field with { NumType = "float" }
                    : field)
            .ToList();

    public List<CategoryDetailFieldReference> DetailFieldsFor(
        string productGroup) =>
        _referenceData.GetDetailFields()
            .Where(field => field.ProductGroup == productGroup)
            .ToList();

    public List<string> Options(string? group)
    {
        var rows = _referenceData.GetDropdownOptions()
            .Where(option => option.OptionGroup == group)
            .OrderBy(option => option.SortOrder)
            .ToList();
        if (rows.Count == 0)
        {
            throw new KeyNotFoundException(
                $"Unknown dropdown option_group: {PythonRepr(group)}. "
                + UnknownOptionGroupMessage);
        }

        if (ChoiceParityContract.IsConstrained(group)
            && (rows.Any(row => row.SortOrder < 0)
                || rows.Select(row => row.SortOrder).Distinct().Count() != rows.Count))
        {
            throw new InvalidDataException(
                $"Invalid sort order for compatibility-constrained choice group '{group}'.");
        }
        var options = rows.Select(row => row.Value).ToList();
        ChoiceParityContract.Validate(group, options);
        return options;
    }

    public bool AllowsConversion(string? productOption) =>
        _referenceData.GetDropdownOptions()
            .FirstOrDefault(option =>
                option.OptionGroup == "CI_PRODUCT_OPTIONS"
                && option.Value == productOption)
            ?.AllowsConversion
        ?? true;

    public double? CiMaxCover(string? productOption) =>
        FindKeyedCap("CI_MAX_COVER", productOption) is { } row
            ? ParseFloat(row.Col2)
            : null;

    public double? BenefitMultipleMax(string? productCode) =>
        FindKeyedCap("BENEFIT_MULTIPLE_MAX", productCode) is { } row
            ? ParseFloat(row.Col2)
            : null;

    public MaxCoverCap? MaxCoverCap(string? productCode)
    {
        var row = FindKeyedCap("MAX_COVER_CAP", productCode);
        return row is null
            ? null
            : new MaxCoverCap(
                ParseFloat(row.Col2),
                string.Equals(
                    row.Col3?.Trim().ToUpperInvariant(),
                    "TRUE",
                    StringComparison.Ordinal));
    }

    public bool IsValidNra(object? value, bool giptip = false)
    {
        var choices = NraChoices(giptip);
        var text = PythonString(value).Trim();
        if (choices.Contains(text, StringComparer.Ordinal)
            || TryPythonIntegerString(value, out var integerValue)
                && choices.Contains(integerValue, StringComparer.Ordinal))
        {
            return true;
        }

        var standardAges = choices
            .Select(ParseNra)
            .Where(age => age.HasValue)
            .Select(age => age!.Value)
            .ToArray();
        var maximumAge = standardAges.DefaultIfEmpty().Max();
        return standardAges.Length > 0
            && IsNumericNra(value)
            && ParseNra(text) is { } customAge
            && customAge >= standardAges.Min()
            && customAge <= maximumAge;
    }

    public bool NraIsCustom(object? value)
    {
        var text = PythonString(value).Trim();
        return string.Equals(text, "custom", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "custom nra", StringComparison.OrdinalIgnoreCase);
    }

    public List<string> NraChoices(bool giptip = false) =>
        Options(giptip ? "NRA_CHOICES_GIPTIP" : "NRA_CHOICES");

    public List<string> ProOptions(string? field)
    {
        var group = field switch
        {
            "period" => "PRO_PERIOD",
            "premium_definition" => "PRO_PREMIUM_DEFINITION",
            "share_pct" => "PRO_SHARE_PCT",
            "pct_of_premium" => "PRO_PCT_OF_PREMIUM",
            _ => null
        };
        if (group is null)
        {
            throw new KeyNotFoundException(
                $"pro_options() has no discrete list for {PythonRepr(field)} — "
                + "see pyside6/rules/category_master_data.py's PRO_TABLES section / "
                + "OpenItems #11.");
        }

        return Options(group);
    }

    public List<CategoryCrossFieldRule> CrossFieldRulesFor(
        string appliesToContains) =>
        _referenceData.GetCrossFieldRules()
            .Where(rule =>
                rule.AppliesTo is not null
                && Regex.IsMatch(
                    rule.AppliesTo,
                    appliesToContains,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .ToList();

    private CategoryKeyedCap? FindKeyedCap(
        string tableName,
        string? key) =>
        key is null
            ? null
            : _referenceData.GetKeyedCaps().FirstOrDefault(row =>
                row.TableName == tableName && row.Col1 == key);

    private static double ParseFloat(string? value)
    {
        ArgumentNullException.ThrowIfNull(value);
        try
        {
            return double.Parse(
                NormalizeNumericUnderscores(value),
                NumberStyles.Float,
                CultureInfo.InvariantCulture);
        }
        catch (FormatException exception)
        {
            throw new ArgumentException(
                "The category reference value is not numeric.",
                nameof(value),
                exception);
        }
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

    private static string PythonRepr(string? value) =>
        value is null
            ? "None"
            : $"'{value.Replace("\\", "\\\\").Replace("'", "\\'", StringComparison.Ordinal)}'";

    private static string PythonString(object? value) =>
        value switch
        {
            null => "None",
            bool boolean => boolean ? "True" : "False",
            double number => PythonFloatString(number),
            float number => PythonFloatString(number),
            IFormattable formattable =>
                formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };

    private static decimal? ParseNra(string value) =>
        decimal.TryParse(
            value,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var parsed)
                ? parsed
                : null;

    private static bool IsNumericNra(object? value) =>
        value is byte or sbyte or short or ushort or int or uint
            or long or ulong or float or double or decimal or BigInteger;

    private static string PythonFloatString(double value)
    {
        var formatted = value.ToString("R", CultureInfo.InvariantCulture);
        var exponentIndex = formatted.IndexOf('E');
        if (exponentIndex >= 0)
        {
            var mantissa = formatted[..exponentIndex];
            var exponent = int.Parse(
                formatted[(exponentIndex + 1)..],
                CultureInfo.InvariantCulture);
            var sign = exponent >= 0 ? "+" : "-";
            return $"{mantissa}e{sign}{Math.Abs(exponent).ToString("D2", CultureInfo.InvariantCulture)}";
        }

        return formatted.Contains('.', StringComparison.Ordinal)
            ? formatted
            : $"{formatted}.0";
    }

    private static bool TryPythonIntegerString(
        object? value,
        out string integerValue)
    {
        switch (value)
        {
            case bool boolean:
                integerValue = boolean ? "1" : "0";
                return true;
            case byte or sbyte or short or ushort or int or uint
                or long or ulong or BigInteger:
                integerValue = Convert.ToString(
                    value,
                    CultureInfo.InvariantCulture)!;
                return true;
            case double number:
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

                integerValue = new BigInteger(number)
                    .ToString(CultureInfo.InvariantCulture);
                return true;
            case float number:
                if (float.IsNaN(number))
                {
                    throw new ArgumentException(
                        "cannot convert float NaN to integer",
                        nameof(value));
                }

                if (float.IsInfinity(number))
                {
                    throw new OverflowException(
                        "cannot convert float infinity to integer");
                }

                integerValue = new BigInteger(number)
                    .ToString(CultureInfo.InvariantCulture);
                return true;
            default:
                integerValue = "";
                return false;
        }
    }
}
