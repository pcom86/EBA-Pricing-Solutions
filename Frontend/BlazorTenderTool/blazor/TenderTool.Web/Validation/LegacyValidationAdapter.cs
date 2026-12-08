#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Validation;

namespace TenderTool.Web.Validation;

public static class LegacyValidationAdapter
{
    public static ValidationIssue Field(ValidationIssue issue, ValidationTarget target) =>
        issue with { Targets = issue.Targets.Count == 0 ? [target] : issue.Targets };

    public static ValidationIssue FromIssue(Issue issue) =>
        new(issue.Area, issue.Field, issue.Index, issue.Message,
            issue.Severity == "warn" ? ValidationSeverity.Warning : ValidationSeverity.Error)
        {
            Targets = issue.Targets
        };

    public static IReadOnlyList<ValidationIssue> ForTarget(
        IEnumerable<Issue> issues, ValidationTarget target) =>
        issues.Where(issue => issue.Targets.Count > 0
                ? issue.Targets.Contains(target)
                : issue.Field == target.Path)
            .Select(issue => Field(FromIssue(issue), target))
            .ToArray();
}
