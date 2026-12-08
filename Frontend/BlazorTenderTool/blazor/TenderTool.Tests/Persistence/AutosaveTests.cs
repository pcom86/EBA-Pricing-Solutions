#nullable enable

using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;

namespace TenderTool.Tests.Persistence;

public sealed class AutosaveTests
{
    [Fact]
    public async Task UpdatesPersistAcrossRepositoryInstancesWithIndependentWorkspaces()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var state = new AppState();
        state.ActiveQuote.Rename("Initial");
        state.AddCategory("Synthetic category");
        var saved = await repository.SaveAsync(new(Guid.NewGuid(), null, state));
        var other = await repository.SaveAsync(new(Guid.NewGuid(), null, new AppState()));
        state.ActiveQuote.Rename("Latest");
        var updated = await repository.SaveAsync(new(saved.WorkspaceId, saved.Version, state));
        Assert.Equal(saved.Version + 1, updated.Version);
        await repository.ReleaseAsync(updated);
        await repository.ReleaseAsync(other);

        var reopened = database.CreateRepository();
        var loaded = await reopened.LoadAsync(updated);

        Assert.Equal("Latest", loaded.ActiveQuote.Name);
        Assert.Equal("Synthetic category", Assert.Single(loaded.Categories.Items).Name);
        Assert.Equal("Quote 1", (await reopened.LoadAsync(other)).ActiveQuote.Name);
        Assert.Equal(2, (await reopened.ListRecoverableAsync()).Count);
    }

    [Fact]
    public async Task StaleWritesAndWorkspaceCollisionsKeepWinningSnapshot()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var id = Guid.NewGuid();
        var original = await repository.SaveAsync(new(id, null, new AppState()));
        var winnerState = new AppState();
        winnerState.ActiveQuote.Rename("Winning snapshot");
        var winner = await repository.SaveAsync(new(id, original.Version, winnerState));

        await Assert.ThrowsAsync<AutosaveException>(() =>
            repository.SaveAsync(new(id, original.Version, new AppState())));
        await Assert.ThrowsAsync<AutosaveException>(() =>
            repository.SaveAsync(new(id, null, new AppState())));
        await repository.ReleaseAsync(winner);

        Assert.Equal("Winning snapshot", (await repository.LoadAsync(winner)).ActiveQuote.Name);
        await Assert.ThrowsAsync<AutosaveException>(() => repository.LoadAsync(original));
        await Assert.ThrowsAsync<AutosaveException>(() => repository.ClearAsync(original));
    }

    [Fact]
    public async Task SerializationAndSizeFailuresPreservePreviousSnapshot()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var state = new AppState();
        state.ActiveQuote.Rename("Preserved");
        var saved = await repository.SaveAsync(new(Guid.NewGuid(), null, state));
        state.Summary["invalid_number"] = JsonValue.Create(double.NaN);

        await Assert.ThrowsAsync<AutosaveException>(() =>
            repository.SaveAsync(new(saved.WorkspaceId, saved.Version, state)));
        var limited = database.CreateRepository(database.Options with { MaximumSnapshotBytes = 1 });
        await Assert.ThrowsAsync<AutosaveException>(() =>
            limited.SaveAsync(new(saved.WorkspaceId, saved.Version, new AppState())));
        await repository.ReleaseAsync(saved);

        Assert.Equal("Preserved", (await repository.LoadAsync(saved)).ActiveQuote.Name);
    }

    [Fact]
    public async Task CancellationDoesNotWriteOrClearSnapshots()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var saved = await repository.SaveAsync(new(Guid.NewGuid(), null, new AppState()));
        await repository.ReleaseAsync(saved);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.SaveAsync(new(saved.WorkspaceId, saved.Version, new AppState()), cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.ListRecoverableAsync(cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.LoadAsync(saved, cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.ClearAsync(saved, cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.ReleaseAsync(saved, cancellation.Token));

        Assert.Single(await repository.ListRecoverableAsync());
    }

    [Fact]
    public async Task LiveLeasesExcludeRecoveryUntilReleasedOrExpired()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var saved = await repository.SaveAsync(new(Guid.NewGuid(), null, new AppState()));
        Assert.Empty(await repository.ListRecoverableAsync());
        await Assert.ThrowsAsync<AutosaveException>(() => repository.LoadAsync(saved));
        await Assert.ThrowsAsync<AutosaveException>(() => repository.ClearAsync(saved));
        database.Clock.Advance(database.Options.LeaseDuration - TimeSpan.FromTicks(1));
        Assert.Empty(await repository.ListRecoverableAsync());

        database.Clock.Advance(TimeSpan.FromTicks(1));

        Assert.Single(await repository.ListRecoverableAsync());
        Assert.Single((await repository.LoadAsync(saved)).Quotes);
    }

    [Fact]
    public async Task ExpiryAtThirtyDayBoundaryPrunesOnlyExpiredSnapshots()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var expired = await repository.SaveAsync(new(Guid.NewGuid(), null, new AppState()));
        database.Clock.Advance(database.Options.Retention - TimeSpan.FromTicks(1));
        Assert.Single(await repository.ListRecoverableAsync());
        var live = await repository.SaveAsync(new(Guid.NewGuid(), null, new AppState()));
        database.Clock.Advance(TimeSpan.FromTicks(1));

        Assert.Empty(await repository.ListRecoverableAsync());
        await Assert.ThrowsAsync<AutosaveException>(() => repository.LoadAsync(expired));
        await using var context = database.CreateDbContext();
        Assert.Equal(live.WorkspaceId, (await context.Autosaves.SingleAsync()).WorkspaceId);
    }

    [Fact]
    public async Task RecoveryOrderingIsNewestFirstWithStableWorkspaceTieBreak()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var firstId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var secondId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        await repository.SaveAsync(new(secondId, null, new AppState()));
        await repository.SaveAsync(new(firstId, null, new AppState()));
        database.Clock.Advance(TimeSpan.FromMinutes(1));
        var latest = await repository.SaveAsync(new(Guid.NewGuid(), null, new AppState()));
        database.Clock.Advance(database.Options.LeaseDuration);

        var entries = await repository.ListRecoverableAsync();

        Assert.Equal([latest.WorkspaceId, firstId, secondId], entries.Select(entry => entry.WorkspaceId));
    }
}
