#nullable enable

namespace TenderTool.Domain.Rules;

public sealed record MemberSuggestion(
    string Field,
    string Current,
    string Proposed,
    string Reason,
    string Rule = "");
