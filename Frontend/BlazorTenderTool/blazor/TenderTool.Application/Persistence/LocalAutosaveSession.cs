#nullable enable

using TenderTool.Domain.Core;

namespace TenderTool.Application.Persistence;

public sealed class LocalAutosaveSession(AppState state, IAutosaveRepository repository)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Guid _workspaceId = Guid.NewGuid();

    public AutosaveEntry? Current { get; private set; }

    public bool IsConnected { get; private set; }

    public async Task SetConnectionAsync(bool connected, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            IsConnected = connected;
            if (Current is { } entry)
            {
                if (connected)
                {
                    Current = await repository.SaveAsync(
                        new AutosaveWrite(_workspaceId, entry.Version, state), cancellationToken);
                }
                else
                {
                    await repository.ReleaseAsync(entry, cancellationToken);
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Current = await repository.SaveAsync(
                new AutosaveWrite(_workspaceId, Current?.Version, state), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RecoverAsync(AutosaveEntry entry, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var recovered = await repository.LoadAsync(entry, cancellationToken);
            await ReplaceCoreAsync(recovered, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ReplaceAsync(AppState candidate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await ReplaceCoreAsync(candidate, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ReplaceCoreAsync(AppState candidate, CancellationToken cancellationToken)
    {
        var saved = await repository.SaveAsync(
            new AutosaveWrite(_workspaceId, Current?.Version, candidate), cancellationToken);
        state.RestoreFrom(candidate);
        Current = saved;
    }

    public async Task ReleaseAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (Current is { } entry)
            {
                await repository.ReleaseAsync(entry, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
