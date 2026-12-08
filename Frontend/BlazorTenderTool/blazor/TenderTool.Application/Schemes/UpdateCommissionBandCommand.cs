#nullable enable

namespace TenderTool.Application.Schemes;

public sealed record UpdateCommissionBandCommand(
    Guid Id,
    int BandNumber,
    decimal Rate,
    decimal? Threshold,
    bool IsActive,
    string ExpectedConcurrencyToken,
    string ChangeReason);
