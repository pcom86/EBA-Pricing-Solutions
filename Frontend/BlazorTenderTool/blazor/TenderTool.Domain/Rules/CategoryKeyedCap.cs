#nullable enable

namespace TenderTool.Domain.Rules;

public sealed record CategoryKeyedCap(
    string TableName,
    string? Col1,
    string? Col2,
    string? Col3,
    string? Col4 = null);
