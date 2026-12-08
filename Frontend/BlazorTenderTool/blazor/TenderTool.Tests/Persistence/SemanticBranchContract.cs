#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed record SemanticBranchContract(
    string Persistence,
    Type Projection,
    Type Fixture,
    IReadOnlyDictionary<string, (Type TestType, string Method)> Evidence,
    int? Unexplained);
