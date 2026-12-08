#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed record SemanticRunnerResult(HashSet<string> Passed, LineageMetadataEvidence Metadata);
