#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Rules;

internal sealed class ChoiceReferenceFixture : ICategoryReferenceData
{
    public static CategoryMasterData MasterData() => new(new ChoiceReferenceFixture());

    public static IReadOnlyList<CategoryDropdownOption> Options { get; } =
        new Dictionary<string, string[]>
        {
            ["DISABILITY_TYPES"] =
                ["Own Occ, Any Empl", "Own Occ, Own Empl", "Alt Occ, Any Empl",
                    "Alt Occ, Own Empl", "Any Occ, Any Empl"],
            ["EXTENDED_DISABILITY_TYPES"] = ["Alt Occ, Any Empl", "Any Occ, Any Empl"],
            ["INITIAL_PERIODS"] =
                ["6 months", "9 months", "12 months", "15 months",
                    "18 months", "21 months", "24 months"],
            ["YES_NO"] = ["No", "Yes"],
            ["WAIVER_PCT_SPECIFIED"] = ["N/A", "Same For All", "As Per Data"],
            ["HCC_PAYMENT_PERIODS"] = ["12", "24"],
            ["PAYMENT_TYPES"] = ["As Per Member Data", "Nominal Amount"],
            ["ESCALATION_TYPES_HCC"] = ["Same as Core", "Indemnify", "Other"],
            ["MEMBER_GENDER"] = ["M", "F"],
            ["MEMBER_STATUS"] = ["A", "DB", "P", "IH", "S"],
            ["MEMBER_JUDGEMENT"] = ["Allow", "Investigate"]
        }.SelectMany(group => group.Value.Select((value, order) =>
            new CategoryDropdownOption(group.Key, value, order))).ToArray();

    public IReadOnlyList<CategoryFieldReference> GetFields() => [];
    public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];
    public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() => Options;
    public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() => [];
    public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];
}
