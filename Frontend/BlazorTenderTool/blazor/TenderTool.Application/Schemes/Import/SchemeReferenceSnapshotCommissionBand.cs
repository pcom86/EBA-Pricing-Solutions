#nullable enable

namespace TenderTool.Application.Schemes.Import;

/// <summary>
/// Rate and Threshold are JSON number tokens. They are bound directly to decimal by
/// System.Text.Json, never through double.
/// </summary>
public sealed record SchemeReferenceSnapshotCommissionBand
{
    public required string CommissionScale { get; init; }

    public required string Intermediary { get; init; }

    public required int BandNumber { get; init; }

    public required decimal Rate { get; init; }

    public required decimal? Threshold { get; init; }
}
