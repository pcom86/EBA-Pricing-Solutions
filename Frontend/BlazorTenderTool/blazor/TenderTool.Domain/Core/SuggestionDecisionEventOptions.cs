#nullable enable

using System.Text.Json.Nodes;

namespace TenderTool.Domain.Core;

public sealed record SuggestionDecisionEventOptions
{
    public object? Decision { get; init; } = MemberLineage.DecisionAccepted;

    public object? SuggestionSource { get; init; }

    public object? RuleVersion { get; init; }

    public object? Reason { get; init; }

    public object? ModelVersion { get; init; }

    public object? Confidence { get; init; }
}
