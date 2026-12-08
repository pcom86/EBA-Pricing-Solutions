#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed record SemanticAggregateEvidence(
    int SaveLoadDifferences,
    int AutosaveDifferences,
    int CopyDifferences,
    int PortDifferences,
    int LineageUnexplained);
