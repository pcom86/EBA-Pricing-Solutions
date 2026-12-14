#nullable enable

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.PricingApi;

namespace TenderTool.Tests.Persistence;

public sealed class LegacyAutosaveMigratorTests
{
    [Fact]
    public async Task Migration_imports_legacy_rows_and_preserves_source_database()
    {
        var sourcePath = Path.Combine(
            Path.GetTempPath(), $"autosave-migration-{Guid.NewGuid():N}.sqlite3");
        var rows = new[]
        {
            (Guid.NewGuid(), 2L, 638900000000000000L, 638900000000000000L, new byte[] { 1, 2, 3 }),
            (Guid.NewGuid(), 5L, 638900000000000001L, 638900000000000001L, new byte[] { 4, 5 }),
        };
        await CreateLegacyDatabaseAsync(sourcePath, rows);

        var handler = new MigrationHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        var api = new PricingApiClient(http, new PricingApiOptions
        {
            BaseUrl = "http://localhost/",
        });

        try
        {
            var result = await new LegacyAutosaveMigrator(api, 1024).MigrateAsync(sourcePath);

            Assert.Equal(2, result.ImportedCount);
            Assert.False(result.AlreadyComplete);
            Assert.Equal(2, handler.ImportedRows.Count);
            Assert.True(handler.CompletedFingerprint is { Length: 64 });
            Assert.All(handler.ImportedRows, row =>
                Assert.Equal(rows.Single(source => source.Item1 == row.WorkspaceId).Item5, row.Snapshot));

            await using (var verify = new SqliteConnection(
                new SqliteConnectionStringBuilder
                {
                    DataSource = sourcePath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false,
                }.ToString()))
            {
                await verify.OpenAsync();
                await using var command = verify.CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM Autosaves";
                Assert.Equal(2L, Convert.ToInt64(await command.ExecuteScalarAsync()));
            }
        }
        finally
        {
            File.Delete(sourcePath);
        }
    }

    [Fact]
    public async Task Migration_skips_import_when_source_fingerprint_is_already_complete()
    {
        var sourcePath = Path.Combine(
            Path.GetTempPath(), $"autosave-migration-{Guid.NewGuid():N}.sqlite3");
        await CreateLegacyDatabaseAsync(
            sourcePath,
            [(Guid.NewGuid(), 1L, 638900000000000000L, 638900000000000000L, new byte[] { 9 })]);
        var handler = new MigrationHandler { IsComplete = true };
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        var api = new PricingApiClient(http, new PricingApiOptions { BaseUrl = "http://localhost/" });

        try
        {
            var result = await new LegacyAutosaveMigrator(api, 1024).MigrateAsync(sourcePath);

            Assert.True(result.AlreadyComplete);
            Assert.Empty(handler.ImportedRows);
            Assert.Null(handler.CompletedFingerprint);
        }
        finally
        {
            File.Delete(sourcePath);
        }
    }

    private static async Task CreateLegacyDatabaseAsync(
        string path,
        IEnumerable<(Guid Id, long Version, long SavedAt, long LeaseUntil, byte[] Snapshot)> rows)
    {
        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        await connection.OpenAsync();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                CREATE TABLE Autosaves (
                    WorkspaceId TEXT PRIMARY KEY,
                    Version INTEGER NOT NULL,
                    SavedAtTicks INTEGER NOT NULL,
                    LeaseUntilTicks INTEGER NOT NULL,
                    Snapshot BLOB NOT NULL
                )
                """;
            await command.ExecuteNonQueryAsync();
        }

        foreach (var row in rows)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO Autosaves
                    (WorkspaceId, Version, SavedAtTicks, LeaseUntilTicks, Snapshot)
                VALUES ($id, $version, $savedAt, $leaseUntil, $snapshot)
                """;
            command.Parameters.AddWithValue("$id", row.Id.ToString("D"));
            command.Parameters.AddWithValue("$version", row.Version);
            command.Parameters.AddWithValue("$savedAt", row.SavedAt);
            command.Parameters.AddWithValue("$leaseUntil", row.LeaseUntil);
            command.Parameters.AddWithValue("$snapshot", row.Snapshot);
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed class MigrationHandler : HttpMessageHandler
    {
        public bool IsComplete { get; init; }
        public string? CompletedFingerprint { get; private set; }
        public List<ImportedAutosave> ImportedRows { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get
                && path.StartsWith("/api/v1/autosaves/legacy-migrations/", StringComparison.Ordinal))
            {
                return Json(new { completed = IsComplete });
            }

            if (request.Method == HttpMethod.Post && path == "/api/v1/autosaves/legacy/import")
            {
                using var document = JsonDocument.Parse(
                    await request.Content!.ReadAsStringAsync(cancellationToken));
                var root = document.RootElement;
                ImportedRows.Add(new ImportedAutosave(
                    root.GetProperty("workspace_id").GetGuid(),
                    Convert.FromBase64String(root.GetProperty("snapshot_base64").GetString()!)));
                return Json(new { imported = true });
            }

            if (request.Method == HttpMethod.Post
                && path.StartsWith("/api/v1/autosaves/legacy-migrations/", StringComparison.Ordinal))
            {
                CompletedFingerprint = path.Split('/')[5];
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            throw new InvalidOperationException($"Unexpected request: {request.Method} {path}");
        }

        private static HttpResponseMessage Json(object body) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(body),
                    Encoding.UTF8,
                    "application/json"),
            };
    }

    private sealed record ImportedAutosave(Guid WorkspaceId, byte[] Snapshot);
}
