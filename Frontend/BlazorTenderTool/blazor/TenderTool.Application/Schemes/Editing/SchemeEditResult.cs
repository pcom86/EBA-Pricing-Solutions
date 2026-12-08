#nullable enable

using TenderTool.Domain.Schemes;
using TenderTool.Domain.Validation;

namespace TenderTool.Application.Schemes.Editing;

public sealed record SchemeEditResult(
    Scheme Value,
    IReadOnlyList<ValidationIssue> Issues);
