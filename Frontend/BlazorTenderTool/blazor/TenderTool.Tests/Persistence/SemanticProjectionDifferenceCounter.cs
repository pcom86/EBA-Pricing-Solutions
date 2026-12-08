#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed class SemanticProjectionDifferenceCounter
{
    private readonly Dictionary<string, int[]> _counts = new(StringComparer.Ordinal)
    {
        ["AppState/root"] = new int[4], ["Scheme"] = new int[4],
        ["Categories"] = new int[4], ["Products"] = new int[4],
        ["Benefits"] = new int[4], ["Members"] = new int[4],
        ["Lineage"] = new int[4], ["Summary"] = new int[4]
    };

    public void Compare(int operation, IReadOnlyDictionary<string, string> expected,
        IReadOnlyDictionary<string, string> actual)
    {
        foreach (var path in expected.Keys.Union(actual.Keys, StringComparer.Ordinal))
        {
            var branch = Classify(path);
            if (!expected.TryGetValue(path, out var before)
                || !actual.TryGetValue(path, out var after) || before != after)
                _counts[branch][operation]++;
        }
    }

    public IReadOnlyList<SemanticBranchEvidence> Results() =>
        _counts.Select(pair => new SemanticBranchEvidence(pair.Key, null, pair.Value[0], pair.Value[1],
            pair.Value[2], pair.Value[3], null, ["SemanticBranchDifferenceTests"], null, null)).ToArray();

    private static string Classify(string path)
    {
        if (path.StartsWith("AppState.Categories", StringComparison.Ordinal)) return "Categories";
        if (path.StartsWith("AppState.Summary", StringComparison.Ordinal)) return "Summary";
        if (path is "AppState.ActiveIndex" or "AppState.Quotes") return "AppState/root";
        var index = path.IndexOf("].", StringComparison.Ordinal);
        if (!path.StartsWith("AppState.Quotes[", StringComparison.Ordinal) || index < 0)
            throw new InvalidOperationException($"Unclassified semantic path: {path}");
        var relative = path[(index + 2)..];
        if (relative == "Name") return "AppState/root";
        if (relative == "Scheme" || relative.StartsWith("Scheme[", StringComparison.Ordinal)) return "Scheme";
        if (relative.StartsWith("Members.Lineage", StringComparison.Ordinal)) return "Lineage";
        if (relative.StartsWith("Members.", StringComparison.Ordinal)) return "Members";
        if (relative.StartsWith("Benefits", StringComparison.Ordinal)
            || relative.StartsWith("PremiumRefund", StringComparison.Ordinal)) return "Benefits";
        if (relative.StartsWith("Products", StringComparison.Ordinal)
            || relative.StartsWith("Selection", StringComparison.Ordinal)
            || relative.StartsWith("SchemeCodes", StringComparison.Ordinal)
            || relative.StartsWith("PreferredVariants", StringComparison.Ordinal)
            || relative.StartsWith("AllocationKeys", StringComparison.Ordinal)) return "Products";
        throw new InvalidOperationException($"Unclassified semantic path: {path}");
    }
}
