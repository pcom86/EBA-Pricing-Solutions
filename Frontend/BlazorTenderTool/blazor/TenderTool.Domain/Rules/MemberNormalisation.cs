#nullable enable

using TenderTool.Domain.Quotes;

namespace TenderTool.Domain.Rules;

internal static class MemberNormalisation
{
    private static readonly Dictionary<string, string> GenderWords = new(StringComparer.Ordinal)
    {
        ["MALE"] = "M",
        ["FEMALE"] = "F"
    };
    private static readonly Dictionary<string, string> StatusWords = new(StringComparer.Ordinal)
    {
        ["ACTIVE"] = "A",
        ["PENSIONER"] = "P",
        ["DISABLED"] = "DB",
        ["DISABILITY"] = "DB",
        ["ILL HEALTH"] = "IH"
    };

    public static void AddSuggestions(
        IDictionary<MemberSuggestionKey, MemberSuggestion> suggestions,
        MemberRow row,
        int index,
        MemberChoiceOptions choices)
    {
        var genderRaw = row.Gender ?? string.Empty;
        var gender = MemberText.PythonUpper(MemberText.PythonStrip(genderRaw));
        if (choices.Genders.Contains(gender, StringComparer.Ordinal))
        {
            if (!string.Equals(genderRaw, gender, StringComparison.Ordinal))
            {
                suggestions[new MemberSuggestionKey(index, "gender")] =
                    new MemberSuggestion("gender", genderRaw, gender, MemberData.RuleGenderCase, MemberData.RuleGenderCase);
            }
        }
        else if (GenderWords.TryGetValue(gender, out var wordGender))
        {
            suggestions[new MemberSuggestionKey(index, "gender")] =
                new MemberSuggestion("gender", genderRaw, wordGender, MemberData.RuleGenderWord, MemberData.RuleGenderWord);
        }

        AddStatusSuggestion(suggestions, row.Status, index, choices);
    }

    private static void AddStatusSuggestion(
        IDictionary<MemberSuggestionKey, MemberSuggestion> suggestions,
        string? value,
        int index,
        MemberChoiceOptions choices)
    {
        var raw = value ?? string.Empty;
        var status = MemberText.PythonUpper(MemberText.PythonStrip(raw));
        if (!choices.Statuses.Contains(status, StringComparer.Ordinal))
        {
            if (StatusWords.TryGetValue(MemberData.StatusKey(raw), out var wordStatus))
            {
                suggestions[new MemberSuggestionKey(index, "status")] =
                    new MemberSuggestion("status", raw, wordStatus, MemberData.RuleStatusWord, MemberData.RuleStatusWord);
            }
        }
        else if (!string.Equals(raw, status, StringComparison.Ordinal))
        {
            suggestions[new MemberSuggestionKey(index, "status")] =
                new MemberSuggestion("status", raw, status, MemberData.RuleStatusCase, MemberData.RuleStatusCase);
        }
    }
}
