#nullable enable

namespace TenderTool.Domain.Rules;

public sealed record CategoryCrossFieldRule
{
    public string? AppliesTo { get; init; }
    public string? Field { get; init; }
    public string? RuleType { get; init; }
    public string? DependsOnField { get; init; }
    public string? Condition { get; init; }
    public string? Notes { get; init; }
}
