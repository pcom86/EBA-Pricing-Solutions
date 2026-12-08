#nullable enable

namespace TenderTool.StateGraph;

public static class CanonicalAliasGraph
{
    public static IReadOnlyList<CanonicalStateNode> Create(IReadOnlyList<StateGraphNode> nodes)
    {
        var groups = nodes.GroupBy(node => CanonicalPath(node.Path), StringComparer.Ordinal);
        var result = new List<CanonicalStateNode>();
        foreach (var group in groups.OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var first = group.First();
            if (group.Any(node => node.DeclaringType != first.DeclaringType
                || node.Member != first.Member || node.ValueType != first.ValueType || node.Shape != first.Shape))
                throw new InvalidOperationException($"Incompatible state aliases at {group.Key}.");
            result.Add(new(group.Key, first.DeclaringType, first.Member, first.ValueType,
                first.Shape, group.Select(node => node.Path).Order(StringComparer.Ordinal).ToArray()));
        }
        return result;
    }

    public static string CanonicalPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        const string quotes = "AppState.Quotes[].";
        if (path.StartsWith("AppState.ActiveQuote.", StringComparison.Ordinal))
            return quotes + path["AppState.ActiveQuote.".Length..];
        if (path.StartsWith("AppState._quotes[].", StringComparison.Ordinal))
            return quotes + path["AppState._quotes[].".Length..];
        if (path.StartsWith("AppState._quotesView[].", StringComparison.Ordinal))
            return quotes + path["AppState._quotesView[].".Length..];
        const string schemeAlias = "AppState.Scheme.";
        return path.StartsWith(schemeAlias, StringComparison.Ordinal)
            ? quotes + "Scheme." + path[schemeAlias.Length..]
            : path;
    }
}
