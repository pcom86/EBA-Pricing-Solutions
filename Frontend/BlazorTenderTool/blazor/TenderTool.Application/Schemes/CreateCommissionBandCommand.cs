#nullable enable

namespace TenderTool.Application.Schemes;

public sealed record CreateCommissionBandCommand(
    string CommissionScale,
    string Intermediary,
    int BandNumber,
    decimal Rate,
    decimal? Threshold,
    string ChangeReason);
