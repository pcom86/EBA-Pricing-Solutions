#nullable enable

namespace TenderTool.Domain.Claims;

public sealed record ClaimsProductHistory
{
    public string ProductCode { get; set; } = string.Empty;
    public string CurrentInsurer { get; set; } = string.Empty;
    public string PreviousInsurer { get; set; } = string.Empty;
    public bool? InsurerChanged { get; set; }
    public DateOnly? ExperienceProducedOn { get; set; }
    public List<ClaimsPeriod> Periods { get; set; } = [];

    public ClaimsProductHistory Copy() => this with
    {
        Periods = Periods.Select(period => period.Copy()).ToList()
    };
}
