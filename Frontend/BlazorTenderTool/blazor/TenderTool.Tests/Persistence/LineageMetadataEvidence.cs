#nullable enable

namespace TenderTool.Tests.Persistence;

internal sealed record LineageMetadataEvidence(
    IReadOnlyList<string> PersistencePaths,
    IReadOnlyList<string> AutosavePaths)
{
    public int PersistenceDifferences => PersistencePaths.Count;
    public int AutosaveDifferences => AutosavePaths.Count;
}
