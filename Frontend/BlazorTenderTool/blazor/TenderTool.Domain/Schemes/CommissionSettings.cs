#nullable enable

namespace TenderTool.Domain.Schemes;

public sealed record CommissionSettings
{
    public string ScaleCountry { get; init; } = "South Africa";

    public decimal? PercentageApplied { get; init; } = 1.0m;

    public bool InitialCommission { get; init; }

    public bool CollectionCommission { get; init; }

    public decimal? CollectionFeePercentageOfApi { get; init; }

    public bool IncludeVat { get; init; }

    public bool NamibianStampDuty { get; init; }
}
