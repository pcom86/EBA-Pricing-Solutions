#nullable enable

using TenderTool.Domain.Core;

namespace TenderTool.Application.Progress;

public interface IProgressFileCodec
{
    Task<byte[]> WriteAsync(AppState state, CancellationToken cancellationToken = default);
    Task<AppState> ReadAsync(Stream source, CancellationToken cancellationToken = default);
}
