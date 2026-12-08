#nullable enable

using System.Text.Json.Nodes;

namespace TenderTool.Domain.Core;

public sealed record MemberChangeEventOptions
{
    public string Operation { get; init; } = MemberLineage.OperationCellChange;

    public object? Decision { get; init; } = MemberLineage.DecisionManualChange;

    public object? ChangeSource { get; init; } = MemberLineage.ChangeSourceManualEdit;

    public JsonNode? SuggestedValue { get; init; }

    public object? SuggestionSource { get; init; }

    public object? RuleVersion { get; init; }

    public object? ModelVersion { get; init; }

    public double? Confidence { get; init; }

    public JsonObject? EventMetadata { get; init; }
}
