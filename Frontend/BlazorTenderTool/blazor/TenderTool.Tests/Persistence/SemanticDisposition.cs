#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed record SemanticDisposition(
    string Branch,
    string Path,
    string Disposition,
    string Reason,
    string EvidenceIdentifier);
