#nullable enable

namespace TenderTool.StateGraph;

public sealed record CanonicalStateNode(
    string Path,
    string DeclaringType,
    string Member,
    string ValueType,
    string Shape,
    IReadOnlyList<string> SourcePaths);
