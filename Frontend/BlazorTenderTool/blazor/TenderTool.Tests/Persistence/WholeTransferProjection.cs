#nullable enable

using System.Text.Json;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;

namespace TenderTool.Tests.Persistence;

internal static class WholeTransferProjection
{
    public static IReadOnlyDictionary<string, string> Expected(
        IReadOnlyDictionary<string, string> before,
        IReadOnlyDictionary<string, string> empty,
        int? benefitsIndex, int? membersIndex, QuoteLineage? sourceLineage, Quote destination)
    {
        var oldCount = int.Parse(before["AppState.Quotes"]["array:".Length..]);
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (path, value) in before) result.Add(path, value);
        result["AppState.ActiveIndex"] = oldCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        result["AppState.Quotes"] = $"array:{oldCount + 1}";
        var destinationPrefix = Prefix(oldCount);
        result[destinationPrefix + "Name"] = JsonSerializer.Serialize($"Quote {oldCount + 1}");
        var active = int.Parse(before["AppState.ActiveIndex"], System.Globalization.CultureInfo.InvariantCulture);
        CopyBranch(result, before, Prefix(active), destinationPrefix, IsSchemePath);
        CopyBranch(result, benefitsIndex is null ? empty : before,
            Prefix(benefitsIndex ?? 0), destinationPrefix, IsBenefitPath);
        CopyBranch(result, membersIndex is null ? empty : before,
            Prefix(membersIndex ?? 0), destinationPrefix,
            path => path.StartsWith("Members", StringComparison.Ordinal)
                && !path.StartsWith("Members.Lineage", StringComparison.Ordinal));
        AddExpectedLineage(result, destinationPrefix, sourceLineage, destination.Members.Lineage);
        return result;
    }

    private static void AddExpectedLineage(
        IDictionary<string, string> result, string prefix, QuoteLineage? source, QuoteLineage? actual)
    {
        QuoteLineage? expected = null;
        if (source is not null)
        {
            Assert.NotNull(actual);
            LineageProjectionTests.AssertBranch(source, actual, "whole transfer");
            expected = new QuoteLineage
            {
                SourceDatasetId = source.SourceDatasetId,
                QuoteDatasetId = actual.QuoteDatasetId,
                DerivedFromDatasetId = source.QuoteDatasetId,
                LineageStatus = "active",
                CreatedAt = actual.CreatedAt
            };
        }
        foreach (var (path, value) in LineageStateProjection.Project(expected, true))
            result.Add(prefix + path["Quote.".Length..], value);
    }

    private static void CopyBranch(
        IDictionary<string, string> destination, IReadOnlyDictionary<string, string> source,
        string sourcePrefix, string destinationPrefix, Func<string, bool> include)
    {
        foreach (var (path, value) in source)
        {
            if (!path.StartsWith(sourcePrefix, StringComparison.Ordinal)) continue;
            var relative = path[sourcePrefix.Length..];
            if (include(relative)) destination.Add(destinationPrefix + relative, value);
        }
    }

    private static bool IsSchemePath(string path) =>
        path == "Scheme" || path.StartsWith("Scheme[", StringComparison.Ordinal);

    private static bool IsBenefitPath(string path) =>
        path != "Name" && !IsSchemePath(path)
        && !path.StartsWith("Members", StringComparison.Ordinal);

    private static string Prefix(int index) => $"AppState.Quotes[{index}].";
}
