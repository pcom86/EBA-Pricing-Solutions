#nullable enable

namespace TenderTool.Application.Schemes;

public sealed record CommissionBand(
    Guid Id,
    string CommissionScale,
    string Intermediary,
    int BandNumber,
    decimal Rate,
    decimal? Threshold,
    bool IsActive,
    string ConcurrencyToken);
