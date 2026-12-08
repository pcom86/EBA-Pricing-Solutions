#nullable enable

namespace TenderTool.Domain.Rules;

public readonly record struct MemberSuggestionKey(int RowIndex, string Field);
