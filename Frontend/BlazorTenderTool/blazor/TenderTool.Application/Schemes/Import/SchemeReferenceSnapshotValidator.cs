#nullable enable

using System.Globalization;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Schemes.Import;

/// <summary>
/// Pure validation and normalization of a snapshot. Every problem is collected so an operator
/// sees the full list at once. Nothing is returned unless the entire snapshot is valid.
/// </summary>
public static class SchemeReferenceSnapshotValidator
{
    public const string LegacyParquetSourceType = "LegacyParquet";

    private const int MaxSourceTypeLength = 50;
    private const int MaxSourceNameLength = 260;
    private const int MaxOptionLength = 250;
    private const int MaxNameLength = 200;
    private const int MaxIntermediaryLength = 100;
    private const int MaxBandNumber = 100;
    private const int MaxRateScale = 8;
    private const int MaxThresholdScale = 2;
    private const decimal MaxThreshold = 9_999_999_999_999_999.99m;

    private const string DoerNormalizedRole = "DOER";
    private const string CheckerNormalizedRole = "CHECKER";
    private const string NoCommissionNormalizedScale = "NO COMMISSION";
    private const string WildcardIntermediary = "*";

    private static readonly DateOnly MinimumSettingsDate = new(2000, 1, 1);
    private static readonly DateOnly MaximumSettingsDate = new(2100, 12, 31);

    public static SchemeReferenceSnapshotValidationResult Validate(SchemeReferenceSnapshot? snapshot)
    {
        var errors = new List<string>();

        if (snapshot is null)
        {
            errors.Add("The snapshot is empty.");
            return Fail(errors);
        }

        if (snapshot.SchemaVersion != SchemeReferenceSnapshot.SupportedSchemaVersion)
        {
            errors.Add($"schemaVersion must be {SchemeReferenceSnapshot.SupportedSchemaVersion}.");
        }

        var source = ValidateSource(snapshot.Source, errors);
        var settings = ValidateSettings(snapshot.Settings, errors);
        var options = ValidateOptions(snapshot.Options, errors);
        var doerCheckers = ValidateDoerCheckers(snapshot.DoerCheckerAssignments, options, errors);
        var secondaryIndustries = ValidateSecondaryIndustries(snapshot.SecondaryIndustries, options, errors);
        var commissionBands = ValidateCommissionBands(snapshot.CommissionBands, options, errors);

        if (errors.Count > 0 || source is null || settings is null)
        {
            return Fail(errors);
        }

        var validated = new ValidatedSchemeReferenceSnapshot(
            source.Value.Type,
            source.Value.Name,
            SchemeReferenceSnapshot.SupportedSchemaVersion,
            settings.EffectiveDataMinimumDate,
            settings.CalculationMinimumDate,
            settings.CommencementMinimumDate,
            FlattenOptions(options),
            doerCheckers!,
            secondaryIndustries!,
            commissionBands!);

        return new SchemeReferenceSnapshotValidationResult(validated, []);
    }

    private static IReadOnlyList<ValidatedSchemeOption> FlattenOptions(
        IReadOnlyDictionary<SchemeReferenceList, IReadOnlyList<ValidatedSchemeOption>> options) =>
        Enum.GetValues<SchemeReferenceList>()
            .Where(options.ContainsKey)
            .SelectMany(list => options[list])
            .ToArray();

    private static SchemeReferenceSnapshotValidationResult Fail(IReadOnlyList<string> errors) =>
        new(null, errors);

    private static (string Type, string Name)? ValidateSource(
        SchemeReferenceSnapshotSource? source,
        List<string> errors)
    {
        if (source is null)
        {
            errors.Add("source is missing.");
            return null;
        }

        var valid = true;

        if (source.Type is not LegacyParquetSourceType)
        {
            errors.Add($"source.type '{source.Type}' is not a supported source type.");
            valid = false;
        }

        if (!IsCanonicalText(source.Name, MaxSourceNameLength, "source.name", errors))
        {
            valid = false;
        }

        return valid ? (source.Type, source.Name) : null;
    }

    private static SchemeReferenceSnapshotSettings? ValidateSettings(
        SchemeReferenceSnapshotSettings? settings,
        List<string> errors)
    {
        if (settings is null)
        {
            errors.Add("settings is missing.");
            return null;
        }

        ValidateSettingsDate(settings.EffectiveDataMinimumDate, "settings.effectiveDataMinimumDate", errors);
        ValidateSettingsDate(settings.CalculationMinimumDate, "settings.calculationMinimumDate", errors);
        ValidateSettingsDate(settings.CommencementMinimumDate, "settings.commencementMinimumDate", errors);

        return settings;
    }

    private static void ValidateSettingsDate(DateOnly value, string path, List<string> errors)
    {
        if (value < MinimumSettingsDate || value > MaximumSettingsDate)
        {
            errors.Add($"{path} is outside the supported range.");
        }
    }

    private static IReadOnlyDictionary<SchemeReferenceList, IReadOnlyList<ValidatedSchemeOption>>
        ValidateOptions(SchemeReferenceSnapshotOptions? options, List<string> errors)
    {
        var result = new Dictionary<SchemeReferenceList, IReadOnlyList<ValidatedSchemeOption>>();

        if (options is null)
        {
            errors.Add("options is missing.");
            return result;
        }

        AddOptions(result, SchemeReferenceList.QuoteType, options.QuoteType, "options.quoteType", errors);
        AddOptions(result, SchemeReferenceList.QuoteGroup, options.QuoteGroup, "options.quoteGroup", errors);
        AddOptions(result, SchemeReferenceList.QuoteNumber, options.QuoteNumber, "options.quoteNumber", errors);
        AddOptions(result, SchemeReferenceList.Intermediary, options.Intermediary, "options.intermediary", errors);
        AddOptions(result, SchemeReferenceList.Branch, options.Branch, "options.branch", errors);
        AddOptions(result, SchemeReferenceList.CommissionScale, options.CommissionScale, "options.commissionScale", errors);
        AddOptions(result, SchemeReferenceList.PremiumFrequency, options.PremiumFrequency, "options.premiumFrequency", errors);
        AddOptions(result, SchemeReferenceList.FeeStructure, options.FeeStructure, "options.feeStructure", errors);
        AddOptions(result, SchemeReferenceList.PrimaryIndustry, options.PrimaryIndustry, "options.primaryIndustry", errors);
        AddOptions(result, SchemeReferenceList.Region, options.Region, "options.region", errors);
        AddOptions(result, SchemeReferenceList.SalaryDefinition, options.SalaryDefinition, "options.salaryDefinition", errors);

        return result;
    }

    private static void AddOptions(
        Dictionary<SchemeReferenceList, IReadOnlyList<ValidatedSchemeOption>> target,
        SchemeReferenceList list,
        IReadOnlyList<string>? values,
        string path,
        List<string> errors)
    {
        if (values is null)
        {
            errors.Add($"{path} is missing.");
            return;
        }

        if (values.Count == 0)
        {
            errors.Add($"{path} must not be empty.");
            return;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var rows = new List<ValidatedSchemeOption>(values.Count);

        for (var index = 0; index < values.Count; index++)
        {
            var itemPath = $"{path}[{index}]";
            var value = values[index];

            if (!IsCanonicalText(value, MaxOptionLength, itemPath, errors))
            {
                continue;
            }

            if (list == SchemeReferenceList.QuoteNumber && !IsCanonicalQuoteNumber(value))
            {
                errors.Add($"{itemPath} must be a Quote Number from 1 to {TenderState.MaxQuotes}.");
                continue;
            }

            var normalized = ReferenceDataText.Normalize(value);
            if (!seen.Add(normalized))
            {
                errors.Add($"{itemPath} duplicates another {path} value after normalization.");
                continue;
            }

            rows.Add(new ValidatedSchemeOption(list, value, normalized, index + 1));
        }

        target[list] = rows;
    }

    private static IReadOnlyList<ValidatedDoerCheckerAssignment>? ValidateDoerCheckers(
        IReadOnlyList<SchemeReferenceSnapshotDoerChecker>? assignments,
        IReadOnlyDictionary<SchemeReferenceList, IReadOnlyList<ValidatedSchemeOption>> options,
        List<string> errors)
    {
        if (assignments is null)
        {
            errors.Add("doerCheckerAssignments is missing.");
            return null;
        }

        var quoteTypes = LookupByNormalized(options, SchemeReferenceList.QuoteType);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var displayOrders = new Dictionary<string, int>(StringComparer.Ordinal);
        var rows = new List<ValidatedDoerCheckerAssignment>(assignments.Count);
        var valid = true;

        for (var index = 0; index < assignments.Count; index++)
        {
            var path = $"doerCheckerAssignments[{index}]";
            var assignment = assignments[index];

            if (assignment is null)
            {
                errors.Add($"{path} is missing.");
                valid = false;
                continue;
            }

            var role = ResolveRole(assignment.Role);
            var quoteType = assignment.QuoteType is null
                ? null
                : quoteTypes.GetValueOrDefault(ReferenceDataText.Normalize(assignment.QuoteType));

            if (role is null)
            {
                errors.Add($"{path}.role must be 'Doer' or 'Checker'.");
                valid = false;
            }

            if (quoteType is null)
            {
                errors.Add($"{path}.quoteType is not a Quote Type option.");
                valid = false;
            }

            // Legacy names carry surrounding whitespace; the trimmed value is the stored display name.
            var name = assignment.Name?.Trim();
            if (!IsCanonicalText(name, MaxNameLength, $"{path}.name", errors))
            {
                valid = false;
            }

            if (role is null || quoteType is null || name is null || !IsValidNameText(name))
            {
                continue;
            }

            var normalizedName = ReferenceDataText.Normalize(name);
            var key = $"{role}|{quoteType.NormalizedValue}|{normalizedName}";
            if (!seen.Add(key))
            {
                errors.Add($"{path} duplicates another doer/checker assignment after normalization.");
                valid = false;
                continue;
            }

            var group = $"{role}|{quoteType.NormalizedValue}";
            var displayOrder = displayOrders.GetValueOrDefault(group) + 1;
            displayOrders[group] = displayOrder;

            rows.Add(new ValidatedDoerCheckerAssignment(
                role,
                ReferenceDataText.Normalize(role),
                quoteType.Value,
                quoteType.NormalizedValue,
                name,
                normalizedName,
                displayOrder));
        }

        return valid ? rows : null;
    }

    private static IReadOnlyList<ValidatedSecondaryIndustry>? ValidateSecondaryIndustries(
        IReadOnlyList<SchemeReferenceSnapshotSecondaryIndustry>? industries,
        IReadOnlyDictionary<SchemeReferenceList, IReadOnlyList<ValidatedSchemeOption>> options,
        List<string> errors)
    {
        if (industries is null)
        {
            errors.Add("secondaryIndustries is missing.");
            return null;
        }

        var primaries = LookupByNormalized(options, SchemeReferenceList.PrimaryIndustry);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var displayOrders = new Dictionary<string, int>(StringComparer.Ordinal);
        var rows = new List<ValidatedSecondaryIndustry>(industries.Count);
        var valid = true;

        for (var index = 0; index < industries.Count; index++)
        {
            var path = $"secondaryIndustries[{index}]";
            var industry = industries[index];

            if (industry is null)
            {
                errors.Add($"{path} is missing.");
                valid = false;
                continue;
            }

            var primary = industry.PrimaryIndustry is null
                ? null
                : primaries.GetValueOrDefault(ReferenceDataText.Normalize(industry.PrimaryIndustry));

            if (primary is null)
            {
                errors.Add($"{path}.primaryIndustry is not a Primary Industry option (orphaned secondary industry).");
                valid = false;
            }

            if (!IsCanonicalText(industry.Value, MaxOptionLength, $"{path}.value", errors))
            {
                valid = false;
            }

            if (primary is null || industry.Value is null || !IsValidNameText(industry.Value))
            {
                continue;
            }

            var normalizedValue = ReferenceDataText.Normalize(industry.Value);
            var key = $"{primary.NormalizedValue}|{normalizedValue}";
            if (!seen.Add(key))
            {
                errors.Add($"{path} duplicates another secondary industry under the same primary after normalization.");
                valid = false;
                continue;
            }

            var displayOrder = displayOrders.GetValueOrDefault(primary.NormalizedValue) + 1;
            displayOrders[primary.NormalizedValue] = displayOrder;

            rows.Add(new ValidatedSecondaryIndustry(
                primary.Value,
                primary.NormalizedValue,
                industry.Value,
                normalizedValue,
                displayOrder));
        }

        return valid ? rows : null;
    }

    private static IReadOnlyList<ValidatedCommissionBand>? ValidateCommissionBands(
        IReadOnlyList<SchemeReferenceSnapshotCommissionBand>? bands,
        IReadOnlyDictionary<SchemeReferenceList, IReadOnlyList<ValidatedSchemeOption>> options,
        List<string> errors)
    {
        if (bands is null)
        {
            errors.Add("commissionBands is missing.");
            return null;
        }

        var scales = LookupByNormalized(options, SchemeReferenceList.CommissionScale);
        var intermediaries = LookupByNormalized(options, SchemeReferenceList.Intermediary);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var rows = new List<ValidatedCommissionBand>(bands.Count);
        var valid = true;

        for (var index = 0; index < bands.Count; index++)
        {
            var path = $"commissionBands[{index}]";
            var band = bands[index];

            if (band is null)
            {
                errors.Add($"{path} is missing.");
                valid = false;
                continue;
            }

            var scale = band.CommissionScale is null
                ? null
                : scales.GetValueOrDefault(ReferenceDataText.Normalize(band.CommissionScale));

            if (scale is null)
            {
                errors.Add($"{path}.commissionScale is not a Commission Scale option.");
                valid = false;
                continue;
            }

            var intermediary = ResolveIntermediary(band, scale.NormalizedValue, intermediaries, path, errors);
            if (intermediary is null)
            {
                valid = false;
            }

            if (band.BandNumber is < 1 or > MaxBandNumber)
            {
                errors.Add($"{path}.bandNumber must be from 1 to {MaxBandNumber}.");
                valid = false;
            }

            var rateValid = ValidateRate(band.Rate, path, errors);
            var thresholdValid = ValidateThreshold(band.Threshold, path, errors);
            if (!rateValid || !thresholdValid)
            {
                valid = false;
            }

            if (intermediary is null || band.BandNumber is < 1 or > MaxBandNumber || !rateValid || !thresholdValid)
            {
                continue;
            }

            var key = $"{scale.NormalizedValue}|{intermediary.NormalizedValue}|{band.BandNumber}";
            if (!seen.Add(key))
            {
                errors.Add($"{path} duplicates another commission band (scale, intermediary, band number).");
                valid = false;
                continue;
            }

            rows.Add(new ValidatedCommissionBand(
                scale.Value,
                scale.NormalizedValue,
                intermediary.Value,
                intermediary.NormalizedValue,
                band.BandNumber,
                band.Rate,
                band.Threshold));
        }

        return valid ? rows : null;
    }

    private static ValidatedIntermediary? ResolveIntermediary(
        SchemeReferenceSnapshotCommissionBand band,
        string normalizedScale,
        IReadOnlyDictionary<string, ValidatedSchemeOption> intermediaries,
        string path,
        List<string> errors)
    {
        if (normalizedScale == NoCommissionNormalizedScale)
        {
            if (band.Intermediary != WildcardIntermediary)
            {
                errors.Add($"{path}.intermediary must be '*' for the No Commission scale.");
                return null;
            }

            return new ValidatedIntermediary(WildcardIntermediary, WildcardIntermediary);
        }

        if (band.Intermediary is null)
        {
            errors.Add($"{path}.intermediary is missing.");
            return null;
        }

        var normalized = ReferenceDataText.Normalize(band.Intermediary);
        if (normalized.Length > MaxIntermediaryLength || !intermediaries.TryGetValue(normalized, out var option))
        {
            errors.Add($"{path}.intermediary is not an Intermediary option.");
            return null;
        }

        return new ValidatedIntermediary(option.Value, option.NormalizedValue);
    }

    private static bool ValidateRate(decimal rate, string path, List<string> errors)
    {
        if (rate < 0m || rate > 1m)
        {
            errors.Add($"{path}.rate must be between 0 and 1.");
            return false;
        }

        if (rate.Scale > MaxRateScale)
        {
            errors.Add($"{path}.rate must have at most {MaxRateScale} decimal places.");
            return false;
        }

        return true;
    }

    private static bool ValidateThreshold(decimal? threshold, string path, List<string> errors)
    {
        if (threshold is null)
        {
            return true;
        }

        var value = threshold.Value;
        if (value < 0m || value > MaxThreshold)
        {
            errors.Add($"{path}.threshold is out of range.");
            return false;
        }

        if (value.Scale > MaxThresholdScale)
        {
            errors.Add($"{path}.threshold must have at most {MaxThresholdScale} decimal places.");
            return false;
        }

        return true;
    }

    private static string? ResolveRole(string? role)
    {
        if (role is null)
        {
            return null;
        }

        return ReferenceDataText.Normalize(role) switch
        {
            DoerNormalizedRole => "Doer",
            CheckerNormalizedRole => "Checker",
            _ => null,
        };
    }

    private static Dictionary<string, ValidatedSchemeOption> LookupByNormalized(
        IReadOnlyDictionary<SchemeReferenceList, IReadOnlyList<ValidatedSchemeOption>> options,
        SchemeReferenceList list)
    {
        var lookup = new Dictionary<string, ValidatedSchemeOption>(StringComparer.Ordinal);
        if (options.TryGetValue(list, out var rows))
        {
            foreach (var row in rows)
            {
                lookup[row.NormalizedValue] = row;
            }
        }

        return lookup;
    }

    private static bool IsCanonicalText(string? value, int maxLength, string path, List<string> errors)
    {
        if (value is null)
        {
            errors.Add($"{path} is missing.");
            return false;
        }

        if (value.Length == 0 || value.Trim().Length == 0)
        {
            errors.Add($"{path} must not be empty.");
            return false;
        }

        if (value != value.Trim())
        {
            errors.Add($"{path} must not have leading or trailing whitespace.");
            return false;
        }

        if (value.Length > maxLength)
        {
            errors.Add($"{path} exceeds {maxLength} characters.");
            return false;
        }

        return true;
    }

    private static bool IsValidNameText(string value) =>
        value.Length > 0 && value == value.Trim() && value.Length <= MaxNameLength;

    private static bool IsCanonicalQuoteNumber(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
        && number is >= 1 and <= TenderState.MaxQuotes
        && number.ToString(CultureInfo.InvariantCulture) == value;

    private sealed record ValidatedIntermediary(string Value, string NormalizedValue);
}
