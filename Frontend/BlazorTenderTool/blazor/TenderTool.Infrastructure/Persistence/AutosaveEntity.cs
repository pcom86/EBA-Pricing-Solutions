#nullable enable

namespace TenderTool.Infrastructure.Persistence;

public sealed class AutosaveEntity
{
    public Guid WorkspaceId { get; set; }
    public long Version { get; set; }
    public long SavedAtTicks { get; set; }
    public long LeaseUntilTicks { get; set; }
    public byte[] Snapshot { get; set; } = [];
}
