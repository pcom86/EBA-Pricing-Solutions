#nullable enable

namespace TenderTool.Domain.Claims;

public sealed class ClaimsPeriod
{
    public string Insurer { get; set; } = string.Empty;
    public DateOnly? Start { get; set; }
    public DateOnly? End { get; set; }
    public decimal? Incurred { get; set; }
    public decimal? Paid { get; set; }
    public decimal? Premium { get; set; }
    public decimal? Exposure { get; set; }
    public int? ClaimCount { get; set; }
    public string Source { get; set; } = string.Empty;

    public bool HasExperience => Incurred is not null || Paid is not null || ClaimCount is not null;

    public ClaimsPeriod Copy() => (ClaimsPeriod)MemberwiseClone();
}
