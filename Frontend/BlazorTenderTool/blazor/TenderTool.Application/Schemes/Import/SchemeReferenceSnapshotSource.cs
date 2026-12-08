#nullable enable

namespace TenderTool.Application.Schemes.Import;

public sealed record SchemeReferenceSnapshotSource
{
    public required string Type { get; init; }

    public required string Name { get; init; }
}
