#nullable enable

using TenderTool.Domain.Validation;

namespace TenderTool.Application.Benefits;

public sealed record BenefitFieldEditResult(
    bool Succeeded,
    string? Error,
    IReadOnlyList<ValidationIssue> Issues)
{
    public static BenefitFieldEditResult Success(
        IReadOnlyList<ValidationIssue> issues) =>
        new(true, null, issues);

    public static BenefitFieldEditResult Failure(string error) =>
        new(false, error, []);
}
