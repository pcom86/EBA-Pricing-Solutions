#nullable enable

namespace TenderTool.Domain.Validation;

public sealed record ValidationTarget(string Form, string Path, string? ItemId = null);
