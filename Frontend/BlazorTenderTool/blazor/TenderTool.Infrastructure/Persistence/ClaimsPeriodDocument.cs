#nullable enable

namespace TenderTool.Infrastructure.Persistence;

public sealed record ClaimsPeriodDocument
{
    public string Insurer { get; init; } = string.Empty;
    public DateOnly? Start { get; init; }
    public DateOnly? End { get; init; }
    public decimal? Incurred { get; init; }
    public decimal? Paid { get; init; }
    public decimal? Premium { get; init; }
    public decimal? Exposure { get; init; }
    public int? ClaimCount { get; init; }
    public string Source { get; init; } = string.Empty;
}
