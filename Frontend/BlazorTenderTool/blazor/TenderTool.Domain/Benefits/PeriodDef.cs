#nullable enable

namespace TenderTool.Domain.Benefits;

public sealed record PeriodDef
{
    public string DisabilityType { get; set; } = "Own Occ, Any Empl";
    public string InitialPeriod { get; set; } = "24 months";
    public string WaiverIncluded { get; set; } = "No";
    public List<BenefitLayer> Layers { get; set; } = CreateDefaultLayers();
    public decimal? PlusAdditionalPct { get; set; } = 0m;
    public decimal? PlusAdditionalThreshold { get; set; } = 0m;
    public decimal? OverallMaximum { get; set; } = 300000m;

    public PeriodDef Copy() =>
        this with
        {
            Layers = Layers.Select(layer => layer with { }).ToList()
        };

    private static List<BenefitLayer> CreateDefaultLayers() =>
    [
        new() { Pct = 0.75m, Threshold = 99999999m },
        new() { Pct = 0m, Threshold = 0m },
        new() { Pct = 0m, Threshold = 0m },
        new() { Pct = 0m, Threshold = 0m }
    ];
}
