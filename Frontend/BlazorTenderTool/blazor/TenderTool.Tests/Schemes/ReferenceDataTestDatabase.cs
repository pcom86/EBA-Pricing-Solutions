#nullable enable

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TenderTool.Infrastructure.Schemes.Persistence;

namespace TenderTool.Tests.Schemes;

internal sealed class ReferenceDataTestDatabase : IAsyncDisposable
{
    private ReferenceDataTestDatabase(
        SqliteConnection connection,
        ReferenceDataDbContext context)
    {
        Connection = connection;
        Context = context;
    }

    public SqliteConnection Connection { get; }

    public ReferenceDataDbContext Context { get; }

    public static async Task<ReferenceDataTestDatabase> CreateAsync(
        SaveChangesInterceptor? interceptor = null)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var builder = new DbContextOptionsBuilder<ReferenceDataDbContext>()
            .UseSqlite(connection);

        if (interceptor is not null)
        {
            builder.AddInterceptors(interceptor);
        }

        var context = new ReferenceDataDbContext(builder.Options);
        await context.Database.EnsureCreatedAsync();

        return new ReferenceDataTestDatabase(connection, context);
    }

    public async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
        await Connection.DisposeAsync();
    }
}
