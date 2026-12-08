#nullable enable

using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Core;

namespace TenderTool.Tests.Persistence;

public sealed class AutosaveRecoveryTests
{
    [Fact]
    public async Task RecoveryPersistsCopyBeforeApplyingToSharedStateAndKeepsOriginal()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var original = new AppState();
        original.AddQuote();
        original.ActiveQuote.Rename("Recovered quote");
        original.AddCategory("Recovered category");
        original.Summary["label"] = "Recovered summary";
        original.ActiveQuote.Members.Lineage = MemberLineage.NewQuoteLineage();
        var saved = await repository.SaveAsync(new(Guid.NewGuid(), null, original));
        await repository.ReleaseAsync(saved);
        var current = new AppState();
        var service = new QuoteService(current);
        var session = new LocalAutosaveSession(current, repository);

        await session.RecoverAsync(saved);

        Assert.Equal("Recovered quote", service.ActiveQuote.Name);
        Assert.Equal(1, service.ActiveIndex);
        Assert.Equal("Recovered category", Assert.Single(current.Categories.Items).Name);
        Assert.Equal("Recovered summary", current.Summary["label"]!.GetValue<string>());
        Assert.Equal(original.ActiveQuote.Members.Lineage.QuoteDatasetId,
            current.ActiveQuote.Members.Lineage!.QuoteDatasetId);
        Assert.NotEqual(saved.WorkspaceId, session.Current!.WorkspaceId);
        Assert.Equal(saved, Assert.Single(await repository.ListRecoverableAsync()));
        await session.ReleaseAsync();
        var loaded = await repository.LoadAsync(session.Current);
        Assert.Equal("Recovered quote", loaded.ActiveQuote.Name);
        Assert.Equal(2, (await repository.ListRecoverableAsync()).Count);
    }

    [Fact]
    public async Task FailedRecoveryWriteKeepsCurrentStateAndOriginalSnapshot()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var original = new AppState();
        original.ActiveQuote.Rename("Recoverable");
        var saved = await repository.SaveAsync(new(Guid.NewGuid(), null, original));
        await repository.ReleaseAsync(saved);
        var current = new AppState();
        current.ActiveQuote.Rename("Unsaved work");
        var before = current.ActiveQuote;
        var limited = database.CreateRepository(database.Options with { MaximumSnapshotBytes = 1 });
        var session = new LocalAutosaveSession(current, limited);

        await Assert.ThrowsAsync<AutosaveException>(() => session.RecoverAsync(saved));

        Assert.Same(before, current.ActiveQuote);
        Assert.Equal("Unsaved work", current.ActiveQuote.Name);
        Assert.Null(session.Current);
        Assert.Equal("Recoverable", (await repository.LoadAsync(saved)).ActiveQuote.Name);
    }

    [Fact]
    public async Task CorruptRecoveryDoesNotReplaceCurrentState()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var saved = await repository.SaveAsync(new(Guid.NewGuid(), null, new AppState()));
        await repository.ReleaseAsync(saved);
        await using (var context = database.CreateDbContext())
        {
            var entity = await context.Autosaves.SingleAsync();
            entity.Snapshot = [0x00, 0xFF];
            await context.SaveChangesAsync();
        }

        var current = new AppState();
        current.ActiveQuote.Rename("Preserved current work");
        var session = new LocalAutosaveSession(current, repository);

        await Assert.ThrowsAsync<AutosaveException>(() => session.RecoverAsync(saved));

        Assert.Equal("Preserved current work", current.ActiveQuote.Name);
        Assert.Null(session.Current);
        Assert.Single(await repository.ListRecoverableAsync());
    }

    [Fact]
    public async Task ClearingInactiveSnapshotDoesNotDeleteOtherWorkspaces()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var first = await repository.SaveAsync(new(Guid.NewGuid(), null, new AppState()));
        var second = await repository.SaveAsync(new(Guid.NewGuid(), null, new AppState()));
        await repository.ReleaseAsync(first);
        await repository.ReleaseAsync(second);

        await repository.ClearAsync(first);

        Assert.Equal(second, Assert.Single(await repository.ListRecoverableAsync()));
        await Assert.ThrowsAsync<AutosaveException>(() => repository.LoadAsync(first));
        await Assert.ThrowsAsync<AutosaveException>(() => repository.ClearAsync(first));
    }

    [Fact]
    public async Task SavingSessionAgainRenewsItsLiveLease()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var state = new AppState();
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var previous = session.Current!;
        database.Clock.Advance(database.Options.LeaseDuration - TimeSpan.FromSeconds(1));
        state.ActiveQuote.Rename("Latest work");
        await session.SaveAsync();
        database.Clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Empty(await repository.ListRecoverableAsync());
        Assert.True(session.Current!.Version > previous.Version);
        await session.ReleaseAsync();
        Assert.Equal("Latest work", (await repository.LoadAsync(session.Current)).ActiveQuote.Name);
    }

    [Fact]
    public async Task DisconnectMakesSnapshotRecoverableAndReconnectRenewsLease()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var session = new LocalAutosaveSession(new AppState(), repository);
        await session.SetConnectionAsync(true);
        await session.SaveAsync();
        Assert.True(session.IsConnected);
        Assert.Empty(await repository.ListRecoverableAsync());

        await session.SetConnectionAsync(false);

        Assert.False(session.IsConnected);
        Assert.Equal(session.Current, Assert.Single(await repository.ListRecoverableAsync()));
        await session.SetConnectionAsync(true);
        Assert.True(session.IsConnected);
        Assert.Empty(await repository.ListRecoverableAsync());
    }
}
