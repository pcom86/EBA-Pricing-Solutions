#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed record SemanticObligation(
    string Branch,
    string Id,
    bool Schema,
    IReadOnlyList<string> EvidenceIds);
