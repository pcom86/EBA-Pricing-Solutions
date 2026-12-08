#nullable enable

namespace TenderTool.StateGraph;

public sealed record StateGraphNode(
    string Path,
    string DeclaringType,
    string Member,
    string ValueType,
    string Shape);
