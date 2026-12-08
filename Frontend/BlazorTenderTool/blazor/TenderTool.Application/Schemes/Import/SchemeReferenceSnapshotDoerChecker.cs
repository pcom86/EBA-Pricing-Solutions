#nullable enable

namespace TenderTool.Application.Schemes.Import;

public sealed record SchemeReferenceSnapshotDoerChecker
{
    public required string Role { get; init; }

    public required string QuoteType { get; init; }

    public required string Name { get; init; }
}
