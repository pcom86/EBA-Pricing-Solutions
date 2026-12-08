#nullable enable

using System.Reflection;
using System.Text.Json.Nodes;
using TenderTool.Domain.Core;

namespace TenderTool.Tests.Persistence;

internal static class LineageContractEvaluator
{
    public static LineageContractEvidence Evaluate(QuoteLineage lineage)
    {
        var operations = typeof(MemberLineage).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.Name.StartsWith("Operation", StringComparison.Ordinal))
            .Select(field => (string)field.GetRawConstantValue()!).ToHashSet(StringComparer.Ordinal);
        var requiredFields = LineagePayloadContract.EventFields.ToHashSet(StringComparer.Ordinal);
        var actualOperations = lineage.Changes.Select(Operation)
            .OfType<string>().ToHashSet(StringComparer.Ordinal);
        var issues = new List<string>();
        foreach (var operation in operations.Except(LineagePayloadContract.RequiredMetadata.Keys, StringComparer.Ordinal))
            issues.Add($"MemberLineage | operation contract | {operation} | operation");
        foreach (var operation in LineagePayloadContract.RequiredMetadata.Keys.Except(operations, StringComparer.Ordinal))
            issues.Add($"MemberLineage | stale operation contract | {operation} | operation");
        foreach (var operation in actualOperations.Except(operations, StringComparer.Ordinal))
            issues.Add($"MemberLineage | production event | {operation} | operation");
        var coveredFields = lineage.Changes.Count == 0
            ? new HashSet<string>(StringComparer.Ordinal)
            : requiredFields.ToHashSet(StringComparer.Ordinal);
        var coveredKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in lineage.Changes)
            Inspect(item, requiredFields, coveredFields, coveredKeys, issues);
        var expectedKeys = LineagePayloadContract.RequiredMetadata.SelectMany(pair =>
            pair.Value.Select(key => pair.Key + " | " + key)).ToHashSet(StringComparer.Ordinal);
        return new LineageContractEvidence(operations.Count, operations.Intersect(actualOperations).Count(),
            requiredFields.Count, coveredFields.Count, expectedKeys.Count,
            expectedKeys.Intersect(coveredKeys).Count(), issues);
    }

    private static void Inspect(JsonObject item, HashSet<string> requiredFields, HashSet<string> coveredFields,
        HashSet<string> coveredKeys, List<string> issues)
    {
        var operation = Operation(item) ?? "<missing or invalid operation>";
        var fields = item.Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
        coveredFields.IntersectWith(fields);
        foreach (var field in requiredFields.Except(fields, StringComparer.Ordinal))
            issues.Add($"MemberLineage | production event | {operation} | missing {field}");
        foreach (var field in fields.Except(requiredFields, StringComparer.Ordinal))
            issues.Add($"MemberLineage | production event | {operation} | {field}");
        if (Operation(item) is null && fields.Contains("operation"))
            issues.Add($"MemberLineage | production event | {operation} | invalid operation");
        if (!LineagePayloadContract.RequiredMetadata.TryGetValue(operation, out var keys))
            return;
        if (item["metadata"] is not JsonObject metadata)
        {
            issues.Add($"MemberLineage | production event | {operation} | invalid metadata");
            return;
        }
        foreach (var key in keys)
        {
            if (metadata.ContainsKey(key)) coveredKeys.Add(operation + " | " + key);
            else issues.Add($"MemberLineage | production event | {operation} | metadata.{key}");
        }
    }

    private static string? Operation(JsonObject item) =>
        item["operation"] is JsonValue value && value.TryGetValue<string>(out var operation) ? operation : null;
}
