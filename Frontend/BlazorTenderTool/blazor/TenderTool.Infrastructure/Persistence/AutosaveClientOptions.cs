#nullable enable

namespace TenderTool.Infrastructure.Persistence;

public sealed record AutosaveClientOptions
{
    public TimeSpan SaveInterval { get; init; } = TimeSpan.FromSeconds(30);
    public int MaximumSnapshotBytes { get; init; } = 64 * 1024 * 1024;

    public void Validate()
    {
        if (SaveInterval <= TimeSpan.Zero || MaximumSnapshotBytes <= 0)
        {
            throw new ArgumentException("Autosave client options are invalid.", nameof(AutosaveClientOptions));
        }
    }
}
