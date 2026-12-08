#nullable enable

using System.Text.RegularExpressions;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;

namespace TenderTool.Application.Progress;

public sealed class ProgressFileService(
    AppState state,
    IProgressFileCodec codec,
    LocalAutosaveSession autosave)
{
    public async Task<ProgressFileDownload> DownloadAsync(CancellationToken cancellationToken = default)
    {
        var slug = Regex.Replace(state.Scheme.Details.SchemeName ?? string.Empty, "[^A-Za-z0-9]+", "_").Trim('_');
        var fileName = $"{(slug.Length == 0 ? "scheme" : slug)}_progress.ttsave";
        var content = await codec.WriteAsync(state, cancellationToken);
        return new ProgressFileDownload(fileName, content);
    }

    public async Task OpenAsync(Stream source, CancellationToken cancellationToken = default)
    {
        var candidate = await codec.ReadAsync(source, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        await autosave.ReplaceAsync(candidate, cancellationToken);
    }
}
