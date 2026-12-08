#nullable enable

namespace TenderTool.Domain.Validation;

public sealed record ValidationIssue(
    string Area,
    string Field,
    int Index,
    string Message,
    ValidationSeverity Severity = ValidationSeverity.Error)
{
    public IReadOnlyList<ValidationTarget> Targets { get; init; } = [];

    public bool Equals(ValidationIssue? other) => other is not null
        && Area == other.Area && Field == other.Field && Index == other.Index
        && Message == other.Message && Severity == other.Severity;

    public override int GetHashCode() => HashCode.Combine(Area, Field, Index, Message, Severity);
}
