#nullable enable

using System.Text;
using System.Text.Json.Nodes;
using TenderTool.Application.Persistence;
using TenderTool.Application.Progress;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Core;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Progress;
using TenderTool.Tests.Persistence;

namespace TenderTool.Tests.Progress;

public sealed class ProgressFileServiceTests
{
    [Fact]
    public async Task OpeningPersistsDetachedCandidateBeforeReplacingSharedState()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var current = new AppState();
        var originalQuote = current.ActiveQuote;
        var quotes = new QuoteService(current);
        var repository = new ProgressFileTestRepository(database.CreateRepository());
        var session = new LocalAutosaveSession(current, repository);
        await session.SaveAsync();
        var before = session.Current!;
        repository.BeforeSave = write =>
        {
            Assert.Same(originalQuote, current.ActiveQuote);
            Assert.NotSame(current, write.State);
            Assert.Equal("Synthetic opened quote", write.State.ActiveQuote.Name);
        };
        var candidate = new AppState();
        candidate.AddQuote().Rename("Synthetic opened quote");
        candidate.AddCategory("Synthetic category");
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(new StatePersistence().SaveStateJson(candidate)));

        await new ProgressFileService(current, CreateCodec(), session).OpenAsync(source);

        Assert.Equal("Synthetic opened quote", quotes.ActiveQuote.Name);
        Assert.Equal(1, quotes.ActiveIndex);
        Assert.Equal("Synthetic category", Assert.Single(current.Categories.Items).Name);
        Assert.Equal(before.WorkspaceId, session.Current!.WorkspaceId);
        Assert.Equal(before.Version + 1, session.Current.Version);
        await session.ReleaseAsync();
        Assert.Equal("Synthetic opened quote", (await repository.LoadAsync(session.Current)).ActiveQuote.Name);
    }

    [Fact]
    public async Task FailedReplacementKeepsCurrentQuoteAndExistingSnapshotVersion()
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var current = new AppState();
        current.ActiveQuote.Rename("Current work");
        var originalQuote = current.ActiveQuote;
        var repository = new ProgressFileTestRepository(database.CreateRepository());
        var session = new LocalAutosaveSession(current, repository);
        await session.SaveAsync();
        var before = session.Current!;
        repository.RejectWrites = true;
        var candidate = new AppState();
        candidate.ActiveQuote.Rename("Must not be adopted");
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(new StatePersistence().SaveStateJson(candidate)));

        await Assert.ThrowsAsync<AutosaveException>(() =>
            new ProgressFileService(current, CreateCodec(), session).OpenAsync(source));

        Assert.Same(originalQuote, current.ActiveQuote);
        Assert.Equal(before, session.Current);
        await session.ReleaseAsync();
        Assert.Equal("Current work", (await repository.LoadAsync(before)).ActiveQuote.Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MalformedOrCancelledOpeningKeepsCurrentWork(bool cancelled)
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var current = new AppState();
        var originalQuote = current.ActiveQuote;
        var session = new LocalAutosaveSession(current, database.CreateRepository());
        await session.SaveAsync();
        var before = session.Current;
        using var source = new MemoryStream(Encoding.UTF8.GetBytes("not a progress file"));
        using var stop = new CancellationTokenSource();
        if (cancelled)
        {
            await stop.CancelAsync();
        }

        var operation = new ProgressFileService(current, CreateCodec(), session).OpenAsync(source, stop.Token);
        if (cancelled)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation);
        else
            await Assert.ThrowsAsync<ProgressFileException>(() => operation);

        Assert.Same(originalQuote, current.ActiveQuote);
        Assert.Equal(before, session.Current);
    }

    [Theory]
    [InlineData(null, "scheme_progress.ttsave")]
    [InlineData("", "scheme_progress.ttsave")]
    [InlineData("///", "scheme_progress.ttsave")]
    [InlineData("Caf\u00e9 / Scheme.. A", "Caf_Scheme_A_progress.ttsave")]
    public async Task DownloadUsesPythonSlugAndPreservesIncompleteScheme(string? name, string expected)
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var codec = CreateCodec();
        var document = JsonNode.Parse(new StatePersistence().SaveStateJson(new AppState()))!;
        document["payload"]!["quotes"]![0]!["scheme"]!["details"]!["scheme_name"] = name;
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(document.ToJsonString()));
        var state = await codec.ReadAsync(input);
        var service = new ProgressFileService(state, codec, new(state, database.CreateRepository()));

        var download = await service.DownloadAsync();
        using var source = new MemoryStream(download.Content);
        var restored = await codec.ReadAsync(source);

        Assert.Equal(expected, download.FileName);
        Assert.Equal(name, restored.Scheme.Details.SchemeName);
        Assert.Null(restored.Scheme.Details.CommencementDate);
    }

    private static ProgressFileCodec CreateCodec() => new(new StatePersistence(), new ProgressFileLimits
    {
        MaximumUploadBytes = 1024 * 1024,
        MaximumExpandedBytes = 4 * 1024 * 1024,
        MaximumParquetRows = 1000
    });
}
