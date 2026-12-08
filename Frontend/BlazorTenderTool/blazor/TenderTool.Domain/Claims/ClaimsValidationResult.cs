#nullable enable

namespace TenderTool.Domain.Claims;

public sealed record ClaimsValidationResult(IReadOnlyList<ClaimsFinding> Findings)
{
    public bool ClaimsRequirementsMet =>
        Findings.All(finding => finding.Severity != ClaimsFindingSeverity.Error);
}
