#nullable enable

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Schemes;
using TenderTool.Infrastructure.Schemes.Persistence;
using TenderTool.Infrastructure.Schemes.Persistence.Entities;

namespace TenderTool.Tests.Schemes;

public sealed class ReferenceDataDbContextTests
{
    [Fact]
    public async Task SchemaCanBeCreatedInSQLite()
    {
        await using var database =
            await TestDatabase.CreateAsync();

        Assert.True(
            await database.Context.Database
                .CanConnectAsync());

        Assert.NotNull(
            await database.Context.ReferenceDataSettings
                .FindAsync(
                    ReferenceDataSettingsEntity.SingletonId));
    }

    [Fact]
    public async Task DuplicateNormalizedOptionIsRejected()
    {
        await using var database =
            await TestDatabase.CreateAsync();

        var now = DateTimeOffset.UtcNow;

        database.Context.ReferenceOptions.AddRange(
            CreateOption(
                "Manufacturing",
                "MANUFACTURING",
                now),
            CreateOption(
                " manufacturing ",
                "MANUFACTURING",
                now));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => database.Context.SaveChangesAsync());
    }

    [Fact]
    public async Task StaleConcurrencyTokenIsRejected()
    {
        await using var connection =
            new SqliteConnection(
                "Data Source=:memory:");

        await connection.OpenAsync();

        var options =
            new DbContextOptionsBuilder<
                ReferenceDataDbContext>()
            .UseSqlite(connection)
            .Options;

        await using (
            var setup =
                new ReferenceDataDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();

            setup.ReferenceOptions.Add(
                CreateOption(
                    "Manufacturing",
                    "MANUFACTURING",
                    DateTimeOffset.UtcNow));

            await setup.SaveChangesAsync();
        }

        await using var first =
            new ReferenceDataDbContext(options);

        await using var second =
            new ReferenceDataDbContext(options);

        var firstCopy =
            await first.ReferenceOptions.SingleAsync();

        var staleCopy =
            await second.ReferenceOptions.SingleAsync();

        firstCopy.Value = "Manufacturing & Repairs";
        firstCopy.NormalizedValue =
            "MANUFACTURING & REPAIRS";
        firstCopy.ConcurrencyToken =
            Guid.NewGuid().ToString("N");

        await first.SaveChangesAsync();

        staleCopy.Value = "Stale update";
        staleCopy.NormalizedValue =
            "STALE UPDATE";
        staleCopy.ConcurrencyToken =
            Guid.NewGuid().ToString("N");

        await Assert.ThrowsAsync<
            DbUpdateConcurrencyException>(
                () => second.SaveChangesAsync());
    }

    [Fact]
    public async Task AuditRecordRequiresActorAndReasonColumns()
    {
        await using var database =
            await TestDatabase.CreateAsync();

        database.Context.ReferenceDataAudits.Add(
            new ReferenceDataAuditEntity
            {
                EntityType = "ReferenceOption",
                EntityId = Guid.NewGuid().ToString(),
                Operation = "Create",
                ActorId = "user@example.test",
                ChangeReason = "Approved test change",
                OccurredAt = DateTimeOffset.UtcNow,
            });

        await database.Context.SaveChangesAsync();

        var audit =
            await database.Context.ReferenceDataAudits
                .SingleAsync();

        Assert.False(
            string.IsNullOrWhiteSpace(audit.ActorId));

        Assert.False(
            string.IsNullOrWhiteSpace(
                audit.ChangeReason));
    }

    private static ReferenceOptionEntity CreateOption(
        string value,
        string normalizedValue,
        DateTimeOffset now) =>
        new()
        {
            List =
                SchemeReferenceList.PrimaryIndustry,
            Value = value,
            NormalizedValue = normalizedValue,
            DisplayOrder = 1,
            IsActive = true,
            CreatedAt = now,
            ModifiedAt = now,
            CreatedBy = "test-user",
            ModifiedBy = "test-user",
        };

    private sealed class TestDatabase
        : IAsyncDisposable
    {
        private TestDatabase(
            SqliteConnection connection,
            ReferenceDataDbContext context)
        {
            Connection = connection;
            Context = context;
        }

        public SqliteConnection Connection { get; }

        public ReferenceDataDbContext Context { get; }

        public static async Task<TestDatabase>
            CreateAsync()
        {
            var connection =
                new SqliteConnection(
                    "Data Source=:memory:");

            await connection.OpenAsync();

            var options =
                new DbContextOptionsBuilder<
                    ReferenceDataDbContext>()
                .UseSqlite(connection)
                .Options;

            var context =
                new ReferenceDataDbContext(options);

            await context.Database.EnsureCreatedAsync();

            context.ReferenceDataSettings.Add(
                new ReferenceDataSettingsEntity
                {
                    Id =
                        ReferenceDataSettingsEntity
                            .SingletonId,
                    ModifiedAt =
                        DateTimeOffset.UtcNow,
                    ModifiedBy =
                        "system",
                });

            await context.SaveChangesAsync();

            return new TestDatabase(
                connection,
                context);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await Connection.DisposeAsync();
        }
    }
}
