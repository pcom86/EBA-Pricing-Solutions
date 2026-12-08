#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed record SemanticClosureEvidence(
    IReadOnlyList<SemanticBranchEvidence> Branches,
    ProductMatrixResult ProductMatrix,
    LineageContractEvidence Lineage,
    LineageMetadataEvidence Metadata,
    SemanticAggregateEvidence Aggregate,
    IReadOnlyDictionary<string, string[]> SourceTests);
