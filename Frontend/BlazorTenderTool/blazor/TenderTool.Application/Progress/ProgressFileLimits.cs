#nullable enable

namespace TenderTool.Application.Progress;

public sealed record ProgressFileLimits
{
    public required long MaximumUploadBytes { get; init; }
    public required long MaximumExpandedBytes { get; init; }
    public required long MaximumParquetRows { get; init; }

    public void Validate()
    {
        if (MaximumUploadBytes is <= 0 or > int.MaxValue
            || MaximumExpandedBytes is <= 0 or > int.MaxValue
            || MaximumParquetRows is <= 0 or > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(ProgressFileLimits),
                "Progress-file byte and row limits must be positive and fit supported in-memory sizes.");
        }
    }
}
