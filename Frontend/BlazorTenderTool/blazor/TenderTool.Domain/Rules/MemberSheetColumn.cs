#nullable enable

namespace TenderTool.Domain.Rules;

public sealed record MemberSheetColumn(string? Field, string Header, MemberSheetColumnKind Kind);
