#nullable enable

namespace TenderTool.Domain.Schemes;

public sealed record FeeSettings
{
    public string PremiumFrequency { get; init; } = "Monthly";

    public string Structure { get; init; } = "Standard";

    public decimal? GlaAnnualRandFee { get; init; }

    public decimal? GlaAdminFeePercentageOfApi { get; init; }
}
