#nullable enable

using System.IO.Compression;
using Parquet;
using TenderTool.Application.Progress;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Infrastructure.Progress;

internal sealed class ProgressFileGuard
{
    private readonly ProgressFileLimits _limits;

    public ProgressFileGuard(ProgressFileLimits limits)
    {
        limits.Validate();
        _limits = limits;
    }

    public Task<byte[]> ReadUploadAsync(Stream source, CancellationToken cancellationToken) =>
        ReadBoundedAsync(source, _limits.MaximumUploadBytes,
            "The progress file exceeds the configured upload size limit.", cancellationToken);

    public async Task ValidateAsync(byte[] content, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (content.LongLength > _limits.MaximumUploadBytes)
        {
            throw new ProgressFileException("The progress file exceeds the configured upload size limit.");
        }

        if (!StatePersistence.IsContainer(content))
        {
            return;
        }

        using var source = new MemoryStream(content, writable: false);
        using var archive = new ZipArchive(source, ZipArchiveMode.Read);
        ValidateDirectory(archive);
        long expanded = 0;
        long rows = 0;
        foreach (var entry in archive.Entries)
        {
            await using var input = entry.Open();
            var bytes = await ReadBoundedAsync(input, _limits.MaximumExpandedBytes - expanded,
                "The progress file exceeds the configured expanded size limit.", cancellationToken);
            expanded += bytes.LongLength;
            if (entry.FullName.EndsWith(".parquet", StringComparison.OrdinalIgnoreCase))
            {
                rows += await CountRowsAsync(bytes, _limits.MaximumParquetRows - rows, cancellationToken);
            }
        }
    }

    private void ValidateDirectory(ZipArchive archive)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            if (!names.Add(entry.FullName))
            {
                throw new ProgressFileException("The progress archive contains ambiguous duplicate entries.");
            }

            if (entry.Length < 0 || entry.Length > _limits.MaximumExpandedBytes - total)
            {
                throw new ProgressFileException("The progress file exceeds the configured expanded size limit.");
            }

            total += entry.Length;
        }
    }

    private static async Task<long> CountRowsAsync(
        byte[] content, long maximum, CancellationToken cancellationToken)
    {
        using var source = new MemoryStream(content, writable: false);
        await using var reader = await ParquetReader.CreateAsync(source, cancellationToken: cancellationToken);
        long rows = 0;
        for (var index = 0; index < reader.RowGroupCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var group = reader.OpenRowGroupReader(index);
            if (group.RowCount < 0 || group.RowCount > maximum - rows)
            {
                throw new ProgressFileException("The progress file exceeds the configured total Parquet row limit.");
            }

            rows += group.RowCount;
        }

        return rows;
    }

    private static async Task<byte[]> ReadBoundedAsync(
        Stream source, long maximum, string error, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        while (true)
        {
            var count = (int)Math.Min(buffer.Length, maximum - output.Length + 1);
            var read = await source.ReadAsync(buffer.AsMemory(0, count), cancellationToken);
            if (read == 0)
            {
                return output.ToArray();
            }

            if (read > maximum - output.Length)
            {
                throw new ProgressFileException(error);
            }

            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
    }
}
