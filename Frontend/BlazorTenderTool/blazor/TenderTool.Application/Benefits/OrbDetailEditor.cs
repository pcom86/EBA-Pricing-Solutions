#nullable enable

using TenderTool.Application.Persistence;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using System.Globalization;

namespace TenderTool.Application.Benefits;

public sealed class OrbDetailEditor(AppState state, OrbMasterData masterData, LocalAutosaveSession autosave)
{
    public OrbMasterData MasterData => masterData;

    public (Quote Quote, OrbProductDetail Draft) Load(string productCode, CategoryId categoryId)
    {
        var quote = state.ActiveQuote;
        EnsureAllocated(productCode, categoryId, quote);
        var detail = quote.Benefits.GetBenefitDetail(productCode, categoryId) switch
        {
            null => new OrbProductDetail(),
            OrbProductDetail existing => existing,
            _ => throw new InvalidOperationException("The selected benefit detail has an unexpected type.")
        };
        return (quote, (OrbProductDetail)detail.Copy());
    }

    public bool IsActiveQuote(Quote quote) => ReferenceEquals(quote, state.ActiveQuote);

    public static bool IsVisible(string? includeOrb) =>
        !string.IsNullOrWhiteSpace(includeOrb)
        && !string.Equals(includeOrb.Trim(), "no", StringComparison.OrdinalIgnoreCase);

    public static bool IsFlex(OrbProductDetail detail) =>
        detail.BenefitStructure == "Optional Insurance with Flex Options";

    public static bool IsSpecifiedDate(OrbProductDetail detail) =>
        detail.AgeDefinition == "Specified Date";

    public static bool ShowSection(string? section, OrbProductDetail detail) =>
        section is not ("Flexible Risk Benefits Inputs" or "FLEX Categories") || IsFlex(detail);

    public static bool ShowField(string key, OrbProductDetail detail) =>
        key is not ("specified_date_day" or "specified_date_month") || IsSpecifiedDate(detail);

    public IReadOnlyList<string> Choices(OrbFieldInfo field, OrbProductDetail detail) =>
        field.FieldKind switch
        {
            OrbFieldKind.Dropdown => masterData.Options(field.Key),
            OrbFieldKind.ConditionalDropdown when detail.RandOrMultiple is "Rand Amount" or "Multiple" =>
                masterData.ConditionalOptions(field.Key, detail.RandOrMultiple),
            OrbFieldKind.ConditionalDropdown => [],
            _ => throw new InvalidOperationException($"ORB field '{field.Key}' is not a dropdown.")
        };

    public void RefreshConditionalValues(OrbProductDetail detail)
    {
        foreach (var field in masterData.Fields.Where(field => field.FieldKind == OrbFieldKind.ConditionalDropdown))
        {
            var value = ParseNumber(FieldValue(detail, field.Key));
            if (value is not null && !Choices(field, detail).Any(choice => ParseNumber(choice) == value))
                SetFieldValue(detail, field.Key, null);
        }
    }

    public static string? FieldValue(OrbProductDetail detail, string key) => key switch
    {
        "benefit_structure" => detail.BenefitStructure,
        "rand_or_multiple" => detail.RandOrMultiple,
        "max_total_flex_cover" => Format(detail.MaxTotalFlexCover),
        "max_on_joining" => Format(detail.MaxOnJoining),
        "max_at_anniversary" => Format(detail.MaxAtAnniversary),
        "max_life_event" => Format(detail.MaxLifeEvent),
        "age_definition" => detail.AgeDefinition,
        "specified_date_day" => detail.SpecifiedDateDay?.ToString(CultureInfo.InvariantCulture),
        "specified_date_month" => detail.SpecifiedDateMonth,
        "increments_offered" => Format(detail.IncrementsOffered),
        "core_cover_applicable_1" => detail.CoreCoverApplicable1,
        "separate_core_orb_combination_1" => detail.SeparateCoreOrbCombination1,
        "flexible_increments_allowed" => detail.FlexibleIncrementsAllowed,
        "max_level_change" => Format(detail.MaxLevelChange),
        "total_insured_eoh_display_based_on" => detail.TotalInsuredEohDisplayBasedOn,
        "max_voluntary_flex" => Format(detail.MaxVoluntaryFlex),
        "core_cover_applicable_2" => detail.CoreCoverApplicable2,
        "separate_core_orb_combination_2" => detail.SeparateCoreOrbCombination2,
        _ => throw new ArgumentException($"Unknown editable ORB field '{key}'.", nameof(key))
    };

    public static void SetFieldValue(OrbProductDetail detail, string key, string? text)
    {
        var value = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        switch (key)
        {
            case "benefit_structure": detail.BenefitStructure = value; break;
            case "rand_or_multiple": detail.RandOrMultiple = value; break;
            case "max_total_flex_cover": detail.MaxTotalFlexCover = ParseNumber(value); break;
            case "max_on_joining": detail.MaxOnJoining = ParseNumber(value); break;
            case "max_at_anniversary": detail.MaxAtAnniversary = ParseNumber(value); break;
            case "max_life_event": detail.MaxLifeEvent = ParseNumber(value); break;
            case "age_definition": detail.AgeDefinition = value; break;
            case "specified_date_day": detail.SpecifiedDateDay = value is null ? null : int.Parse(value, CultureInfo.InvariantCulture); break;
            case "specified_date_month": detail.SpecifiedDateMonth = value; break;
            case "increments_offered": detail.IncrementsOffered = ParseNumber(value); break;
            case "core_cover_applicable_1": detail.CoreCoverApplicable1 = value; break;
            case "separate_core_orb_combination_1": detail.SeparateCoreOrbCombination1 = value; break;
            case "flexible_increments_allowed": detail.FlexibleIncrementsAllowed = value; break;
            case "max_level_change": detail.MaxLevelChange = ParseNumber(value); break;
            case "total_insured_eoh_display_based_on": detail.TotalInsuredEohDisplayBasedOn = value; break;
            case "max_voluntary_flex": detail.MaxVoluntaryFlex = ParseNumber(value); break;
            case "core_cover_applicable_2": detail.CoreCoverApplicable2 = value; break;
            case "separate_core_orb_combination_2": detail.SeparateCoreOrbCombination2 = value; break;
            default: throw new ArgumentException($"Unknown editable ORB field '{key}'.", nameof(key));
        }
    }

    private static string? Format(decimal? value) => value?.ToString(CultureInfo.InvariantCulture);

    public static decimal? ParseNumber(string? value) =>
        decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    public static bool TrySetFlexMultiple(OrbProductDetail detail, int row, string? text)
    {
        if (!TryParseTableNumber(text, out var value)) return false;
        detail.FlexCategories[row].Multiple = value;
        return true;
    }

    public static bool TrySetAgeBand(IList<decimal?> values, int row, string? text)
    {
        if (!TryParseTableNumber(text, out var value)) return false;
        values[row] = value;
        return true;
    }

    private static bool TryParseTableNumber(string? text, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrEmpty(text)) return false;
        var point = text.IndexOf('.');
        if (point >= 0 && text.Length - point - 1 > 4) return false;
        // This is the PySide table editor range, not a domain or pricing limit.
        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
            && value is >= 0m and <= 1_000_000_000m;
    }

    public IReadOnlyList<Issue> Validate(string productCode, CategoryId categoryId, Quote quote, OrbProductDetail detail)
    {
        EnsureAllocated(productCode, categoryId, quote);
        var category = quote.Benefit(productCode, categoryId) as IProductRuleCategory;
        var issues = ProductRules.CheckOrbFields(productCode, detail, categoryId.Value, category, masterData);
        if (ProductRules.IsOrbActive(category))
            issues.AddRange(AgeBandIntegration.ValidateOrbAgeBands(productCode, detail, categoryId.Value));
        return issues;
    }

    public async Task<IReadOnlyList<Issue>> SaveAsync(
        string productCode, CategoryId categoryId, Quote quote, OrbProductDetail draft,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        EnsureAllocated(productCode, categoryId, quote);
        var candidate = (OrbProductDetail)draft.Copy();
        var issues = Validate(productCode, categoryId, quote, candidate);
        quote.Benefits.SetBenefitDetail(productCode, categoryId, candidate);
        await autosave.SaveAsync(cancellationToken);
        return issues;
    }

    private void EnsureAllocated(string productCode, CategoryId categoryId, Quote quote)
    {
        if (productCode is not ("GLA" or "LSDB" or "CI"))
            throw new ArgumentException("Only GLA, LSDB and CI support ORB details.", nameof(productCode));
        if (!ReferenceEquals(quote, state.ActiveQuote)
            || state.Categories.Get(categoryId) is null || !quote.IsAllocated(productCode, categoryId))
            throw new InvalidOperationException("The selected category is not allocated in the active quote.");
    }
}
