#nullable enable

namespace TenderTool.Infrastructure.Schemes.Persistence.Entities;

public sealed class ReferenceDataVersionEntity
{
    public long Id { get; set; }

    public long Version { get; set; }

    public DateTimeOffset PublishedAt { get; set; }

    public string PublishedBy { get; set; } =
        string.Empty;

    public string? ChangeReason { get; set; }

    public string? SourceType { get; set; }

    public string? SourceName { get; set; }

    public string? SourceChecksum { get; set; }

    public int? SourceSchemaVersion { get; set; }
}
