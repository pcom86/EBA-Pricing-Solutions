#nullable enable

namespace TenderTool.Infrastructure.Schemes.Persistence.Entities;

public sealed class ReferenceDataAuditEntity
{
    public long Id { get; set; }

    public string EntityType { get; set; } =
        string.Empty;

    public string EntityId { get; set; } =
        string.Empty;

    public string Operation { get; set; } =
        string.Empty;

    public string? BeforeJson { get; set; }

    public string? AfterJson { get; set; }

    public string ActorId { get; set; } =
        string.Empty;

    public string ChangeReason { get; set; } =
        string.Empty;

    public DateTimeOffset OccurredAt { get; set; }
}
