#nullable enable

using TenderTool.Domain.Validation;

namespace TenderTool.Web.Validation;

public sealed class ValidationFieldContext(
    string descriptionId,
    ValidationTarget target,
    IReadOnlyList<ValidationIssue> issues)
{
    public IReadOnlyList<ValidationIssue> Issues { get; } = issues;

    public IReadOnlyDictionary<string, object> Attributes(string cssClass)
    {
        var attributes = new Dictionary<string, object>
        {
            ["class"] = cssClass,
            ["data-validation-form"] = target.Form,
            ["data-validation-path"] = target.Path
        };
        if (target.ItemId is not null) attributes["data-validation-item"] = target.ItemId;
        if (Issues.Count > 0) attributes["aria-describedby"] = descriptionId;
        if (Issues.Any(issue => issue.Severity == ValidationSeverity.Error))
        {
            attributes["aria-invalid"] = "true";
            attributes["class"] = $"{cssClass} tt-invalid";
        }
        return attributes;
    }
}
