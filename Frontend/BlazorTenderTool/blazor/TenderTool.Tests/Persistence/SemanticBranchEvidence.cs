#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed record SemanticBranchEvidence(
    string Branch,
    bool? SchemaGuard,
    int SaveLoadDifferences,
    int AutosaveDifferences,
    int CopyDifferences,
    int PortDifferences,
    int? UnexplainedSemanticPaths,
    IReadOnlyList<string> EvidenceIdentifiers,
    IReadOnlyList<string>? ExcludedPaths,
    IReadOnlyList<SemanticDisposition>? Dispositions,
    IReadOnlyList<string>? ExpectedObligations = null,
    IReadOnlyList<string>? CoveredObligations = null,
    IReadOnlyList<string>? MissingObligations = null,
    IReadOnlyList<string>? DisposedObligations = null);
