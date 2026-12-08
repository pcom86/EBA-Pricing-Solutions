#nullable enable

namespace TenderTool.Domain.Benefits;

public sealed record HccWaiver
{
    public string Include { get; set; } = "No";
    public int? PaymentPeriodMonths { get; set; } = 12;
    public string PaymentType { get; set; } = "Nominal Amount";
    public decimal? NominalAmount { get; set; } = 0m;
    public string EscalationType { get; set; } = "Same as Core";
    public decimal? EscalationPct { get; set; } = 0m;
}
