#nullable enable

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

internal sealed class AutosaveTestDatabase(
    SqliteConnection connection,
    DbContextOptions<AutosaveDbContext> contextOptions) : IDbContextFactory<AutosaveDbContext>, IAsyncDisposable
{
    public AutosaveTestClock Clock { get; } = new();
    public AutosaveDatabaseOptions Options { get; } = new() { DatabasePath = ":memory:" };

    public SqliteAutosaveRepository CreateRepository(AutosaveDatabaseOptions? options = null) =>
        new(this, new StatePersistence(), options ?? Options, Clock);

    public AutosaveDbContext CreateDbContext() => new(contextOptions);

    public Task<AutosaveDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateDbContext());
    }

    public static async Task<AutosaveTestDatabase> CreateAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AutosaveDbContext>().UseSqlite(connection).Options;
        var database = new AutosaveTestDatabase(connection, options);
        await using var context = database.CreateDbContext();
        await context.Database.EnsureCreatedAsync();
        return database;
    }

    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
