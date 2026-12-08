#nullable enable

using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;

namespace TenderTool.Tests.Progress;

internal sealed class ProgressFileTestRepository(IAutosaveRepository inner) : IAutosaveRepository
{
    public Action<AutosaveWrite>? BeforeSave { get; set; }
    public bool RejectWrites { get; set; }

    public Task<AutosaveEntry> SaveAsync(AutosaveWrite write, CancellationToken cancellationToken = default)
    {
        BeforeSave?.Invoke(write);
        if (RejectWrites)
        {
            throw new AutosaveException("Synthetic write failure.");
        }

        return inner.SaveAsync(write, cancellationToken);
    }

    public Task<AppState> LoadAsync(AutosaveEntry entry, CancellationToken cancellationToken = default) =>
        inner.LoadAsync(entry, cancellationToken);

    public Task<IReadOnlyList<AutosaveEntry>> ListRecoverableAsync(
        CancellationToken cancellationToken = default) => inner.ListRecoverableAsync(cancellationToken);

    public Task ClearAsync(AutosaveEntry entry, CancellationToken cancellationToken = default) =>
        inner.ClearAsync(entry, cancellationToken);

    public Task ReleaseAsync(AutosaveEntry entry, CancellationToken cancellationToken = default) =>
        inner.ReleaseAsync(entry, cancellationToken);
}
