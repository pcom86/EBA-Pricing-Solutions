#nullable enable

namespace TenderTool.Application.Schemes.Import;

public sealed record SchemeReferenceSnapshotSecondaryIndustry
{
    public required string PrimaryIndustry { get; init; }

    public required string Value { get; init; }
}
