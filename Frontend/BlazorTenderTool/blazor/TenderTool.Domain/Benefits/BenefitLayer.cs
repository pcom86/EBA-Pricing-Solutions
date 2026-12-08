#nullable enable

namespace TenderTool.Domain.Benefits;

public sealed record BenefitLayer
{
    public decimal? Pct { get; set; }
    public decimal? Threshold { get; set; }
}
