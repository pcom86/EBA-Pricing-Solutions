#nullable enable

namespace TenderTool.Infrastructure.Persistence;

public sealed record AutosaveDatabaseOptions
{
    public required string DatabasePath { get; init; }
    public TimeSpan Retention { get; init; } = TimeSpan.FromDays(30);
    public TimeSpan LeaseDuration { get; init; } = TimeSpan.FromMinutes(2);
    public TimeSpan SaveInterval { get; init; } = TimeSpan.FromSeconds(30);
    public int MaximumSnapshotBytes { get; init; } = 64 * 1024 * 1024;
}
