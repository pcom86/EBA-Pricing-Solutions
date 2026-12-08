#nullable enable

using System.Globalization;
using System.Text;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;
using OrbRichProductDetail = TenderTool.Domain.Orb.OrbProductDetail;

namespace TenderTool.Domain.Products;

public static class ProductRules
{
    private const decimal BenefitMultipleMax = 10m;
    private const double OrbNumericTolerance = 1e-9;
    private static readonly HashSet<string> OrbSpecifiedDateFields =
        new(StringComparer.Ordinal) { "specified_date_day", "specified_date_month" };
    private static readonly HashSet<string> OrbFlexStructureFields =
        new(StringComparer.Ordinal)
        {
            "flexible_increments_allowed",
            "total_insured_eoh_display_based_on",
            "core_cover_applicable_2",
            "separate_core_orb_combination_2"
        };

    public static List<Issue> CheckBenefitMultiple(
        string code,
        IProductRuleCategory category,
        int index,
        string attribute = "benefit_multiple",
        string? coverTypeAttribute = null,
        decimal? maximum = null)
    {
        var value = GetField(category, attribute);
        var limit = maximum ?? BenefitMultipleMax;
        if (coverTypeAttribute is not null
            && GetText(category, coverTypeAttribute) != "Multiple")
        {
            return [];
        }

        if (value is null)
        {
            var message = coverTypeAttribute is not null
                ? "Required when cover type is Multiple."
                : "Benefit multiple is required.";
            return [new Issue(code, attribute, index, message)];
        }

        var number = GetNumber(value);
        if (number is null)
        {
            return [];
        }

        if (number <= 0m || number > limit)
        {
            return
            [
                new Issue(
                    code,
                    attribute,
                    index,
                    $"Must be between 0 and {FormatGeneral(limit)}.")
            ];
        }

        return [];
    }

    public static List<Issue> CheckAmount(
        string code,
        IProductRuleCategory category,
        int index,
        string attribute,
        string label,
        bool required = false,
        decimal? minimum = null,
        decimal? maximum = null,
        bool soft = false,
        bool floorInclusive = false)
    {
        var value = GetField(category, attribute);
        if (value is null)
        {
            return required
                ? [new Issue(code, attribute, index, $"{label} is required.")]
                : [];
        }

        var number = GetNumber(value);
        if (number is null)
        {
            return [];
        }

        var floor = minimum ?? 0m;
        if (floorInclusive ? number < floor : number <= floor)
        {
            var message = floorInclusive
                ? $"{label} must not be less than {FormatAmount(floor)}."
                : $"{label} must be greater than {FormatAmount(floor)}.";
            return [new Issue(code, attribute, index, message)];
        }

        if (maximum is not null && number > maximum.Value)
        {
            return soft
                ? [
                    new Issue(
                        code,
                        attribute,
                        index,
                        $"Above the usual maximum of {FormatAmount(maximum.Value)} — non-standard, confirm before pricing.",
                        "warn")
                ]
                : [
                    new Issue(
                        code,
                        attribute,
                        index,
                        $"{label} must not exceed {FormatAmount(maximum.Value)}.")
                ];
        }

        return [];
    }

    public static List<Issue> CheckNra(
        string code,
        IProductRuleCategory category,
        int index,
        CategoryMasterData masterData,
        string attribute = "nra",
        bool required = true,
        bool gipTip = false)
    {
        var value = GetField(category, attribute);
        var rawValue = ToReferenceValue(value);
        if (value is null
            || value.Value.Kind == ProductFieldValueKind.Text
                && string.IsNullOrWhiteSpace(value.Value.TextValue))
        {
            return required
                ? [new Issue(code, attribute, index, "NRA is required.")]
                : [];
        }

        if (masterData.NraIsCustom(rawValue))
        {
            return [];
        }

        if (!masterData.IsValidNra(rawValue, gipTip))
        {
            var choices = string.Join(", ", masterData.NraChoices(gipTip));
            return
            [
                new Issue(code, attribute, index, $"NRA must be one of: {choices}.")
            ];
        }

        return [];
    }

    public static List<Issue> CheckDeferred(
        string code,
        IProductRuleCategory category,
        int index,
        string flag = "deferred_retirals",
        string age = "deferred_retirement_age",
        string nraAttribute = "nra")
    {
        if (!IsTruthy(GetField(category, flag)))
        {
            return [];
        }

        var ageValue = GetNumber(GetField(category, age));
        if (ageValue is null)
        {
            return
            [
                new Issue(code, age, index, "Required when deferred retirals is Yes.")
            ];
        }

        var nraValue = GetField(category, nraAttribute);
        var nra = GetNumber(nraValue);
        if (nraValue is not null
            && nra is not null
            && ageValue.Value < nra.Value)
        {
            return [new Issue(code, age, index, "Must be >= NRA.")];
        }

        if (ageValue.Value > 99m)
        {
            return [new Issue(code, age, index, "Must be <= 99.")];
        }

        return [];
    }

    public static List<Issue> CheckCtc(
        string code,
        IProductRuleCategory category,
        int index,
        string flag = "include_cover_to_continue",
        string definition = "ctc_definition")
    {
        if (IsTruthy(GetField(category, flag))
            && string.IsNullOrWhiteSpace(GetText(category, definition)))
        {
            return
            [
                new Issue(
                    code,
                    definition,
                    index,
                    "CTC definition is required when cover to continue is Yes.")
            ];
        }

        return [];
    }

    public static List<Issue> CheckChoiceFields(
        string code,
        IReadOnlyList<FieldSpec> fieldSpecs,
        IProductRuleCategory category,
        int index)
    {
        var issues = new List<Issue>();
        foreach (var spec in fieldSpecs)
        {
            if (spec.Kind != "text" || spec.Choices is null)
            {
                continue;
            }

            if (!spec.IsEnabled(category))
            {
                continue;
            }

            var value = GetText(category, spec.Key);
            if (!spec.Choices.Contains(value!, StringComparer.Ordinal))
            {
                issues.Add(
                    new Issue(
                        code,
                        spec.Key,
                        index,
                        $"Must be one of: {string.Join(", ", spec.Choices)}."));
            }
        }

        return issues;
    }

    public static string VariantFrom(
        ProductVariantTile tile,
        string defaultValue = "standalone")
    {
        foreach (var value in new[] { tile.LsdbType, tile.CiType, tile.Variant })
        {
            if (IsTruthy(value))
            {
                return Classify(ToPythonString(value));
            }
        }

        if (tile.Fields.TryGetValue("basis", out var basis) && IsTruthy(basis))
        {
            return Classify(ToPythonString(basis));
        }

        if (IsTruthy(tile.Product))
        {
            var product = Classify(ToPythonString(tile.Product));
            if (product is "accelerator" or "standalone" or "guardian" or "eac")
            {
                return product;
            }
        }

        return defaultValue;
    }

    public static List<Issue> CheckNumNonneg(
        string code,
        int index,
        string label,
        decimal? value) =>
        value is not null && value.Value < 0m
            ? [new Issue(code, label, index, "Must not be negative.")]
            : [];

    public static List<Issue> CheckBenefitDetails(
        string code,
        IBenefitValue? detail,
        int index,
        CategoryMasterData masterData)
        => detail is GipTipBenefit benefit
            ? BenefitDetailValidator.Check(code, benefit, index, masterData)
            : [];

    public static List<Issue> CheckPro(PremiumRefund premiumRefund, CategoryMasterData masterData)
    {
        ArgumentNullException.ThrowIfNull(premiumRefund);
        ArgumentNullException.ThrowIfNull(masterData);
        var issues = new List<Issue>();

        var periodChoices = masterData.ProOptions("period")
            .Select(value => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture))
            .Distinct()
            .Order()
            .ToArray();
        if (premiumRefund.Period is null || !periodChoices.Contains(premiumRefund.Period.Value))
        {
            issues.Add(new Issue(
                "PRO",
                "period",
                -1,
                $"Must be one of: {string.Join(", ", periodChoices)}."));
        }

        var premiumDefinitions = masterData.ProOptions("premium_definition");
        if (!premiumDefinitions.Contains(premiumRefund.PremiumDefinition, StringComparer.Ordinal))
        {
            issues.Add(new Issue(
                "PRO",
                "premium_definition",
                -1,
                $"Must be one of: {string.Join(", ", premiumDefinitions)}."));
        }

        var shareRaw = masterData.ProOptions("share_pct");
        var shareChoices = shareRaw
            .Select(value => Math.Round(
                ParsePythonFloat(value) / 100d,
                6,
                MidpointRounding.ToEven))
            .ToHashSet();
        if (premiumRefund.SharePct is null
            || !shareChoices.Contains(Math.Round((double)premiumRefund.SharePct.Value, 6, MidpointRounding.ToEven)))
        {
            issues.Add(new Issue(
                "PRO",
                "share_pct",
                -1,
                $"Must be one of: {string.Join(", ", shareRaw)}%."));
        }

        var percentageRaw = masterData.ProOptions("pct_of_premium");
        var percentageChoices = percentageRaw
            .Select(value => Math.Round(
                ParsePythonFloat(value) / 100d,
                6,
                MidpointRounding.ToEven))
            .ToHashSet();
        if (premiumRefund.PctOfPremium is null
            || !percentageChoices.Contains(
                Math.Round((double)premiumRefund.PctOfPremium.Value, 6, MidpointRounding.ToEven)))
        {
            issues.Add(new Issue(
                "PRO",
                "pct_of_premium",
                -1,
                $"Must be one of: {string.Join(", ", percentageRaw)}%."));
        }

        var yesNo = masterData.Options("YES_NO");
        if (!yesNo.Contains(premiumRefund.LossesCarriedForward, StringComparer.Ordinal))
        {
            issues.Add(new Issue("PRO", "losses_carried_forward", -1, "Must be Yes or No."));
        }

        if (premiumRefund.ProLoading is < 0m)
        {
            issues.Add(new Issue("PRO", "pro_loading", -1, "PRO Loading cannot be negative."));
        }

        return issues;
    }

    public static List<Issue> CheckNumChoice(
        string code,
        IProductRuleCategory category,
        int index,
        string attribute,
        string label,
        IReadOnlyList<string> choices,
        string? coverTypeAttribute = null,
        bool requiredWhenActive = true)
    {
        if (coverTypeAttribute is not null
            && !CoverTypeUsesMultiple(category, coverTypeAttribute))
        {
            return [];
        }

        var value = GetField(category, attribute);
        if (value is null)
        {
            return requiredWhenActive
                ? [new Issue(code, attribute, index, $"{label} is required.")]
                : [];
        }

        var allowed = new HashSet<double>();
        try
        {
            foreach (var choice in choices)
            {
                allowed.Add(Math.Round(ParsePythonFloat(choice), 6, MidpointRounding.ToEven));
            }

            var number = ParsePythonFloat(value.Value);
            if (number is not null
                && allowed.Contains(Math.Round(number.Value, 6, MidpointRounding.ToEven)))
            {
                return [];
            }
        }
        catch (FormatException)
        {
        }
        catch (OverflowException)
        {
        }

        return
        [
            new Issue(
                code,
                attribute,
                index,
                $"{label} must be one of: {string.Join(", ", choices.Select(PythonString))}.")
        ];
    }

    public static bool CoverTypeUsesMultiple(
        IProductRuleCategory category,
        string attribute = "cover_type") =>
        string.Equals(GetText(category, attribute), "Multiple", StringComparison.Ordinal);

    public static bool OrbInOptions(object? value, IReadOnlyList<string> valid)
    {
        if (value is null || value is string text && string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var valueText = PythonString(value);
        if (valid.Contains(valueText, StringComparer.Ordinal)
            || valid.Contains(valueText.Trim(), StringComparer.Ordinal))
        {
            return true;
        }

        if (!TryParsePythonFloat(value, out var number))
        {
            return false;
        }

        foreach (var option in valid)
        {
            if (!TryParsePythonFloat(option, out var optionNumber))
            {
                continue;
            }

            if (optionNumber == number
                || double.IsFinite(optionNumber)
                    && double.IsFinite(number)
                    && Math.Abs(optionNumber - number)
                        <= Math.Max(
                            OrbNumericTolerance * Math.Abs(optionNumber),
                            OrbNumericTolerance))
            {
                return true;
            }
        }

        return false;
    }

    public static string OrbOptionsMsg(IReadOnlyList<string> valid) =>
        valid.Count <= 12
            ? $"Must be one of: {string.Join(", ", valid)}."
            : "Select a value from the list.";

    public static List<Issue> CheckOrbFields(
        string code,
        object? detail,
        int index,
        IProductRuleCategory? category,
        OrbMasterData masterData)
    {
        ArgumentNullException.ThrowIfNull(masterData);
        if (detail is not OrbRichProductDetail orbDetail)
        {
            return [];
        }

        if (!IsOrbActive(category))
        {
            return [];
        }

        var issues = new List<Issue>();
        foreach (var info in masterData.Fields)
        {
            var (exists, value) = GetOrbFieldValue(orbDetail, info.Key);
            if (!exists)
            {
                continue;
            }

            if (OrbSpecifiedDateFields.Contains(info.Key)
                && !string.Equals(orbDetail.AgeDefinition, "Specified Date", StringComparison.Ordinal))
            {
                continue;
            }

            if (OrbFlexStructureFields.Contains(info.Key)
                && !string.Equals(
                    orbDetail.BenefitStructure,
                    "Optional Insurance with Flex Options",
                    StringComparison.Ordinal))
            {
                continue;
            }

            var valid = OrbValidOptions(info, orbDetail, masterData);
            if (valid is not null && !OrbInOptions(value, valid))
            {
                issues.Add(new Issue(code, info.Key, index, OrbOptionsMsg(valid)));
            }
        }

        if (orbDetail.BenefitStructure == "Optional Insurance with Flex Options")
        {
            for (var row = 0; row < orbDetail.FlexCategories.Count; row++)
            {
                if (orbDetail.FlexCategories[row].Multiple is < 0m)
                    issues.Add(new Issue(code, $"flex_categories.{row}.multiple", index,
                        "FLEX multiple must not be negative."));
            }
        }

        return issues;
    }

    private static IReadOnlyList<string>? OrbValidOptions(
        OrbFieldInfo info, OrbRichProductDetail detail, OrbMasterData masterData)
    {
        if (info.Kind == "dropdown")
            return masterData.Options(info.Key);
        if (info.Kind != "conditional_dropdown" || detail.RandOrMultiple is not ("Rand Amount" or "Multiple"))
            return null;
        try
        {
            return masterData.ConditionalOptions(info.Key, detail.RandOrMultiple);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    public static bool IsOrbActive(IProductRuleCategory? category)
    {
        var includeOrb = category is null ? null : GetText(category, "include_orb");
        return !string.IsNullOrWhiteSpace(includeOrb)
            && !string.Equals(includeOrb.Trim(), "no", StringComparison.OrdinalIgnoreCase);
    }

    private static ProductFieldValue? GetField(
        IProductRuleCategory category,
        string key) =>
        category.TryGetFieldValue(key, out var value) ? value : null;

    private static (bool Exists, object? Value) GetOrbFieldValue(
        OrbRichProductDetail detail,
        string key) =>
        key switch
        {
            "benefit_structure" => (true, detail.BenefitStructure),
            "rand_or_multiple" => (true, detail.RandOrMultiple),
            "max_total_flex_cover" => (true, detail.MaxTotalFlexCover),
            "max_on_joining" => (true, detail.MaxOnJoining),
            "max_at_anniversary" => (true, detail.MaxAtAnniversary),
            "max_life_event" => (true, detail.MaxLifeEvent),
            "age_definition" => (true, detail.AgeDefinition),
            "specified_date_day" => (true, detail.SpecifiedDateDay),
            "specified_date_month" => (true, detail.SpecifiedDateMonth),
            "increments_offered" => (true, detail.IncrementsOffered),
            "core_cover_applicable_1" => (true, detail.CoreCoverApplicable1),
            "separate_core_orb_combination_1" => (true, detail.SeparateCoreOrbCombination1),
            "age_bands" => (true, detail.AgeBands),
            "flexible_increments_allowed" => (true, detail.FlexibleIncrementsAllowed),
            "max_level_change" => (true, detail.MaxLevelChange),
            "total_insured_eoh_display_based_on" => (true, detail.TotalInsuredEohDisplayBasedOn),
            "max_voluntary_flex" => (true, detail.MaxVoluntaryFlex),
            "core_cover_applicable_2" => (true, detail.CoreCoverApplicable2),
            "separate_core_orb_combination_2" => (true, detail.SeparateCoreOrbCombination2),
            "flex_categories" => (true, detail.FlexCategories),
            _ => (false, null)
        };

    private static double? ParsePythonFloat(ProductFieldValue value) =>
        TryParsePythonFloat(value, out var number) ? number : null;

    private static bool TryParsePythonFloat(object? value, out double number)
    {
        switch (value)
        {
            case ProductFieldValue fieldValue:
                switch (fieldValue.Kind)
                {
                    case ProductFieldValueKind.Boolean when fieldValue.BooleanValue.HasValue:
                        number = fieldValue.BooleanValue.Value ? 1d : 0d;
                        return true;
                    case ProductFieldValueKind.Integer when fieldValue.IntegerValue.HasValue:
                        number = fieldValue.IntegerValue.Value;
                        return true;
                    case ProductFieldValueKind.Number when fieldValue.NumberValue.HasValue:
                        number = (double)fieldValue.NumberValue.Value;
                        return true;
                    case ProductFieldValueKind.Text:
                                return TryParsePythonFloat(fieldValue.TextValue, out number);
                        }

                break;
            case string text:
                return TryParsePythonFloat(text, out number);
            case bool boolean:
                number = boolean ? 1d : 0d;
                return true;
            case byte byteValue:
                number = byteValue;
                return true;
            case short shortValue:
                number = shortValue;
                return true;
            case int integer:
                number = integer;
                return true;
            case long longInteger:
                number = longInteger;
                return true;
            case float single:
                number = single;
                return true;
            case double floating:
                number = floating;
                return true;
            case decimal decimalValue:
                number = (double)decimalValue;
                return true;
        }

        number = default;
        return false;
    }

    private static double ParsePythonFloat(string value)
    {
        return TryParsePythonFloat(value, out var number)
            ? number
            : throw new FormatException($"could not convert string to float: {PythonString(value)}");
    }

    private static bool TryParsePythonFloat(string? value, out double number)
    {
        if (value is null)
        {
            number = default;
            return false;
        }

        var normalized = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] != '_')
            {
                normalized.Append(value[index]);
                continue;
            }

            if (index == 0
                || index == value.Length - 1
                || !char.IsAsciiDigit(value[index - 1])
                || !char.IsAsciiDigit(value[index + 1]))
            {
                number = default;
                return false;
            }
        }

        return double.TryParse(
            normalized.ToString(),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out number);
    }

    private static string PythonString(object? value) =>
        value switch
        {
            null => "None",
            string text => text,
            bool boolean => boolean ? "True" : "False",
            ProductFieldValue fieldValue => ToPythonString(fieldValue),
            double number => FormatPythonFloat(number),
            float number => FormatPythonFloat(number),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };

    private static decimal? GetNumber(ProductFieldValue? value) =>
        value switch
        {
            { Kind: ProductFieldValueKind.Integer, IntegerValue: { } integer } =>
                integer,
            { Kind: ProductFieldValueKind.Number, NumberValue: { } number } =>
                number,
            _ => null
        };

    private static string? GetText(
        IProductRuleCategory category,
        string key)
    {
        var value = GetField(category, key);
        return value is { Kind: ProductFieldValueKind.Text }
            ? value.Value.TextValue
            : null;
    }

    private static bool IsTruthy(ProductFieldValue? value) =>
        value switch
        {
            { Kind: ProductFieldValueKind.Boolean, BooleanValue: { } boolean } => boolean,
            { Kind: ProductFieldValueKind.Integer, IntegerValue: { } integer } =>
                integer != 0,
            { Kind: ProductFieldValueKind.Number, NumberValue: { } number } =>
                number != 0m,
            { Kind: ProductFieldValueKind.Text, TextValue: { } text } => text.Length != 0,
            _ => false
        };

    private static object? ToReferenceValue(ProductFieldValue? value) =>
        value switch
        {
            { Kind: ProductFieldValueKind.Boolean, BooleanValue: { } boolean } => boolean,
            { Kind: ProductFieldValueKind.Integer, IntegerValue: { } integer } => integer,
            { Kind: ProductFieldValueKind.Number, NumberValue: { } number } => (double)number,
            { Kind: ProductFieldValueKind.Text, TextValue: { } text } => text,
            _ => null
        };

    private static string ToPythonString(ProductFieldValue? value) =>
        value switch
        {
            { Kind: ProductFieldValueKind.Boolean, BooleanValue: { } boolean } =>
                boolean ? "True" : "False",
            { Kind: ProductFieldValueKind.Integer, IntegerValue: { } integer } =>
                integer.ToString(CultureInfo.InvariantCulture),
            { Kind: ProductFieldValueKind.Number, NumberValue: { } number } =>
                FormatPythonFloat((double)number),
            { Kind: ProductFieldValueKind.Text, TextValue: { } text } => text,
            _ => ""
        };

    private static string Classify(string value)
    {
        var normalized = value.Trim().ToLowerInvariant();
        if (normalized.Contains("acc", StringComparison.Ordinal))
        {
            return "accelerator";
        }

        if (normalized.Contains("guardian", StringComparison.Ordinal))
        {
            return "guardian";
        }

        if (normalized.Contains("educate", StringComparison.Ordinal)
            || normalized.Contains("child", StringComparison.Ordinal))
        {
            return "eac";
        }

        if (normalized.Contains("stand", StringComparison.Ordinal) || normalized == "sa")
        {
            return "standalone";
        }

        return normalized;
    }

    private static string FormatAmount(decimal value) =>
        decimal.Round(value, 0, MidpointRounding.ToEven)
            .ToString("N0", CultureInfo.InvariantCulture);

    private static string FormatGeneral(decimal value) =>
        NormalizeExponent(
            ((double)value).ToString("G6", CultureInfo.InvariantCulture));

    private static string FormatPythonFloat(double value)
    {
        var formatted = NormalizeExponent(value.ToString("R", CultureInfo.InvariantCulture));
        return formatted.Contains('.', StringComparison.Ordinal)
            || formatted.Contains('e', StringComparison.Ordinal)
                ? formatted
                : $"{formatted}.0";
    }

    private static string NormalizeExponent(string value)
    {
        var exponentMarker = value.IndexOfAny(['E', 'e']);
        if (exponentMarker < 0)
        {
            return value;
        }

        var mantissa = value[..exponentMarker];
        var exponent = int.Parse(
            value[(exponentMarker + 1)..],
            NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture);
        var sign = exponent >= 0 ? "+" : "-";
        return $"{mantissa}e{sign}{Math.Abs(exponent).ToString("D2", CultureInfo.InvariantCulture)}";
    }
}
