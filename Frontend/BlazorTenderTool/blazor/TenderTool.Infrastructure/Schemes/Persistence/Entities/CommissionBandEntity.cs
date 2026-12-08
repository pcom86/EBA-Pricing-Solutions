#nullable enable

namespace TenderTool.Infrastructure.Schemes.Persistence.Entities;

public sealed class CommissionBandEntity
    : AuditedReferenceEntity
{
    public string CommissionScale { get; set; } =
        string.Empty;

    public string NormalizedCommissionScale { get; set; } =
        string.Empty;

    public string Intermediary { get; set; } =
        string.Empty;

    public string NormalizedIntermediary { get; set; } =
        string.Empty;

    public int BandNumber { get; set; }

    public decimal Rate { get; set; }

    public decimal? Threshold { get; set; }
}
