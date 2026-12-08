#nullable enable

namespace TenderTool.Application.Schemes.Import;

public sealed record ValidatedCommissionBand(
    string CommissionScale,
    string NormalizedCommissionScale,
    string Intermediary,
    string NormalizedIntermediary,
    int BandNumber,
    decimal Rate,
    decimal? Threshold);
