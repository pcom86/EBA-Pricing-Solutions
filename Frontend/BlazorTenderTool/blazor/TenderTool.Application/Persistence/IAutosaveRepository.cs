#nullable enable

using TenderTool.Domain.Core;

namespace TenderTool.Application.Persistence;

public interface IAutosaveRepository
{
    Task<AutosaveEntry> SaveAsync(AutosaveWrite write, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AutosaveEntry>> ListRecoverableAsync(CancellationToken cancellationToken = default);
    Task<AppState> LoadAsync(AutosaveEntry entry, CancellationToken cancellationToken = default);
    Task ClearAsync(AutosaveEntry entry, CancellationToken cancellationToken = default);
    Task ReleaseAsync(AutosaveEntry entry, CancellationToken cancellationToken = default);
}
