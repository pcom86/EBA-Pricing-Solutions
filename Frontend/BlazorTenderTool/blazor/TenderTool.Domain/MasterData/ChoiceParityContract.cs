#nullable enable

using System.Collections.Frozen;

namespace TenderTool.Domain.MasterData;

public static class ChoiceParityContract
{
    private static readonly FrozenDictionary<string, FrozenSet<string>> Supported =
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
        }.ToFrozenDictionary(
            pair => pair.Key,
            pair => pair.Value.ToFrozenSet(StringComparer.Ordinal),
            StringComparer.Ordinal);

    public static void Validate(string? group, IReadOnlyList<string> values)
    {
        if (group is not null && Supported.TryGetValue(group, out var supported)
            && (values.Count != supported.Count || !supported.SetEquals(values)))
        {
            throw new InvalidDataException(
                $"Unsupported changes to compatibility-constrained choice group '{group}'.");
        }
    }

    public static bool IsConstrained(string? group) =>
        group is not null && Supported.ContainsKey(group);
}
