#nullable enable

using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Core;

public sealed record Issue(
    string Area,
    string Field,
    int Index,
    string Message,
    string Severity = "error")
{
    public IReadOnlyList<ValidationTarget> Targets { get; init; } = [];
    public int? RelatedRow { get; init; }

    public bool Equals(Issue? other) => other is not null
        && Area == other.Area && Field == other.Field && Index == other.Index
        && Message == other.Message && Severity == other.Severity;

    public override int GetHashCode() => HashCode.Combine(Area, Field, Index, Message, Severity);
}
