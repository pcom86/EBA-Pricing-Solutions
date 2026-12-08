#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed record LineageContractEvidence(
    int ExpectedOperations,
    int CoveredOperations,
    int ExpectedFields,
    int CoveredFields,
    int ExpectedRequiredPayloadKeys,
    int CoveredRequiredPayloadKeys,
    IReadOnlyList<string> Unclassified);
