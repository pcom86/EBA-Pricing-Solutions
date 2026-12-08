#nullable enable

namespace TenderTool.Infrastructure.Schemes.Persistence.Entities;

public abstract class AuditedReferenceEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public string CreatedBy { get; set; } = string.Empty;

    public DateTimeOffset ModifiedAt { get; set; }

    public string ModifiedBy { get; set; } = string.Empty;

    /// <summary>
    /// Application-managed optimistic concurrency token.
    /// This is portable across SQLite and SQL Server.
    /// </summary>
    public string ConcurrencyToken { get; set; } =
        Guid.NewGuid().ToString("N");
}
