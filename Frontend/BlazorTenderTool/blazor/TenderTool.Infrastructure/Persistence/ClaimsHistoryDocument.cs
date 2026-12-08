#nullable enable

namespace TenderTool.Infrastructure.Persistence;

public sealed record ClaimsHistoryDocument
{
    public string ProductCode { get; init; } = string.Empty;
    public string CurrentInsurer { get; init; } = string.Empty;
    public string PreviousInsurer { get; init; } = string.Empty;
    public bool? InsurerChanged { get; init; }
    public DateOnly? ExperienceProducedOn { get; init; }
    public List<ClaimsPeriodDocument> Periods { get; init; } = [];
}
