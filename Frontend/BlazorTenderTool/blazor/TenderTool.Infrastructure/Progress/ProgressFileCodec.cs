#nullable enable

using System.Text.Json;
using TenderTool.Application.Progress;
using TenderTool.Domain.Core;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Infrastructure.Progress;

public sealed class ProgressFileCodec(StatePersistence persistence, ProgressFileLimits limits)
    : IProgressFileCodec
{
    private readonly ProgressFileGuard _guard = new(limits);

    public async Task<byte[]> WriteAsync(AppState state, CancellationToken cancellationToken = default)
    {
        try
        {
            var content = await persistence.SaveStateBytesAsync(state, cancellationToken);
            await _guard.ValidateAsync(content, cancellationToken);
            return content;
        }
        catch (Exception exception) when (IsFormatFailure(exception))
        {
            throw new ProgressFileException(
                "Progress could not be prepared for download. Check the current tender and retry.", exception);
        }
    }

    public async Task<AppState> ReadAsync(Stream source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        try
        {
            var content = await _guard.ReadUploadAsync(source, cancellationToken);
            await _guard.ValidateAsync(content, cancellationToken);
            var state = await persistence.LoadStateAnyAsync(content, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return state;
        }
        catch (Exception exception) when (IsFormatFailure(exception))
        {
            throw new ProgressFileException(
                "The selected file is not a valid or supported Tender Tool progress file. "
                + "Choose a .ttsave or progress JSON file, not a tender extraction file.", exception);
        }
    }

    private static bool IsFormatFailure(Exception exception) =>
        exception is InvalidDataException or IOException or JsonException or ArgumentException
            or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException
            or OverflowException or FormatException or NotSupportedException;
}
