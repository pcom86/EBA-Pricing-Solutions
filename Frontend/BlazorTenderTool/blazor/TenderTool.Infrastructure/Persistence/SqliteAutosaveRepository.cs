#nullable enable

using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;

namespace TenderTool.Infrastructure.Persistence;

public sealed class SqliteAutosaveRepository(
    IDbContextFactory<AutosaveDbContext> factory,
    StatePersistence persistence,
    AutosaveDatabaseOptions options,
    TimeProvider clock) : IAutosaveRepository
{
    public Task<AutosaveEntry> SaveAsync(AutosaveWrite write, CancellationToken cancellationToken = default) =>
        ExecuteAsync(() => SaveCoreAsync(write, cancellationToken));

    public Task<IReadOnlyList<AutosaveEntry>> ListRecoverableAsync(
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<IReadOnlyList<AutosaveEntry>>(async () =>
        {
            await using var database = await factory.CreateDbContextAsync(cancellationToken);
            var now = clock.GetUtcNow().UtcTicks;
            await PruneAsync(database, now, cancellationToken);
            var entries = await database.Autosaves.AsNoTracking()
                .Where(entry => entry.LeaseUntilTicks <= now)
                .OrderByDescending(entry => entry.SavedAtTicks).ThenBy(entry => entry.WorkspaceId)
                .Select(entry => new AutosaveEntry(
                    entry.WorkspaceId, entry.Version, new DateTimeOffset(entry.SavedAtTicks, TimeSpan.Zero)))
                .ToListAsync(cancellationToken);
            return entries;
        });

    public Task<AppState> LoadAsync(AutosaveEntry entry, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await using var database = await factory.CreateDbContextAsync(cancellationToken);
            var saved = await Recoverable(database, entry).SingleOrDefaultAsync(cancellationToken)
                ?? throw new AutosaveException("The autosave changed, expired or is still in use. Refresh recovery.");
            return await persistence.LoadStateAnyAsync(saved.Snapshot, cancellationToken);
        });

    public Task ClearAsync(AutosaveEntry entry, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await using var database = await factory.CreateDbContextAsync(cancellationToken);
            if (await Recoverable(database, entry).ExecuteDeleteAsync(cancellationToken) != 1)
            {
                throw new AutosaveException("The autosave changed, expired or is still in use. Refresh recovery.");
            }

            return true;
        });

    public Task ReleaseAsync(AutosaveEntry entry, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await using var database = await factory.CreateDbContextAsync(cancellationToken);
            var changed = await database.Autosaves
                .Where(saved => saved.WorkspaceId == entry.WorkspaceId && saved.Version == entry.Version)
                .ExecuteUpdateAsync(update => update.SetProperty(
                    saved => saved.LeaseUntilTicks, clock.GetUtcNow().UtcTicks), cancellationToken);
            if (changed != 1)
            {
                throw new AutosaveException("The autosave changed before its session could be released.");
            }

            return true;
        });

    private async Task<AutosaveEntry> SaveCoreAsync(AutosaveWrite write, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (write.WorkspaceId == Guid.Empty)
        {
            throw new AutosaveException("An autosave workspace identity is required.");
        }

        var bytes = await persistence.SaveStateBytesAsync(write.State, cancellationToken);
        if (bytes.Length > options.MaximumSnapshotBytes)
        {
            throw new AutosaveException("The autosave exceeds the configured snapshot size limit.");
        }

        await using var database = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var saved = await database.Autosaves.SingleOrDefaultAsync(
            entry => entry.WorkspaceId == write.WorkspaceId, cancellationToken);
        if (saved?.Version != write.ExpectedVersion)
        {
            throw new AutosaveException("The autosave changed in another session. The previous snapshot was kept.");
        }

        saved ??= new AutosaveEntity { WorkspaceId = write.WorkspaceId };
        saved.Version++;
        saved.SavedAtTicks = now.UtcTicks;
        saved.LeaseUntilTicks = (now + options.LeaseDuration).UtcTicks;
        saved.Snapshot = bytes;
        if (write.ExpectedVersion is null)
        {
            database.Autosaves.Add(saved);
        }

        await database.SaveChangesAsync(cancellationToken);
        await PruneAsync(database, now.UtcTicks, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new AutosaveEntry(saved.WorkspaceId, saved.Version, now);
    }

    private IQueryable<AutosaveEntity> Recoverable(AutosaveDbContext database, AutosaveEntry entry)
    {
        var now = clock.GetUtcNow().UtcTicks;
        var cutoff = (clock.GetUtcNow() - options.Retention).UtcTicks;
        return database.Autosaves.AsNoTracking().Where(saved =>
            saved.WorkspaceId == entry.WorkspaceId && saved.Version == entry.Version
            && saved.LeaseUntilTicks <= now && saved.SavedAtTicks > cutoff);
    }

    private Task<int> PruneAsync(AutosaveDbContext database, long now, CancellationToken cancellationToken) =>
        database.Autosaves.Where(entry =>
            entry.SavedAtTicks <= now - options.Retention.Ticks && entry.LeaseUntilTicks <= now)
            .ExecuteDeleteAsync(cancellationToken);

    private static async Task<T> ExecuteAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            return await operation();
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException
            or IOException or JsonException or ArgumentException)
        {
            throw new AutosaveException(
                "Local autosave could not complete. The last committed snapshot was kept.", exception);
        }
    }
}
