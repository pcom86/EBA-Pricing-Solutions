#nullable enable

namespace TenderTool.Domain.Claims;

public sealed record ClaimsProductRule
{
    public bool? RequiresHistory { get; init; }
    public bool CheckRecency { get; init; } = true;
    public bool CheckMinimumPeriods { get; init; } = true;
    public bool CheckContinuity { get; init; } = true;
    public bool CheckInsurers { get; init; } = true;
    public bool CheckPreviousInsurer { get; init; } = true;
}
