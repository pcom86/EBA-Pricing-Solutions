#nullable enable

namespace TenderTool.Application.Schemes;

public sealed record ReferenceDataVersion(
    long Version,
    DateTimeOffset PublishedAt,
    string PublishedBy,
    string? ChangeReason);
