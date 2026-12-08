#nullable enable

namespace TenderTool.Domain.Claims;

public sealed record ClaimsRuleSettings
{
    public int MinimumPeriods { get; init; } = 5;
    public int MinimumPreviousInsurerPeriods { get; init; } = 5;
    public int RecencyMonths { get; init; } = 6;
    public ClaimsRecencyBasis? RecencyBasis { get; init; }
    public Dictionary<string, ClaimsProductRule> ProductApplicability { get; init; } =
        new(StringComparer.Ordinal);

    public void Validate()
    {
        if (MinimumPeriods < 1 || MinimumPreviousInsurerPeriods < 1 || RecencyMonths < 1
            || RecencyBasis is { } basis && !Enum.IsDefined(basis))
            throw new ArgumentOutOfRangeException(nameof(MinimumPeriods), "Claims rule thresholds must be positive.");
    }
}
