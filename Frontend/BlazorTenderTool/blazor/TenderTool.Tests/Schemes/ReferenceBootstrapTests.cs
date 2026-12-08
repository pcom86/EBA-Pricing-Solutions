#nullable enable

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Schemes.Import;
using TenderTool.Infrastructure.Schemes.Import;
using TenderTool.Infrastructure.Schemes.Persistence;
using TenderTool.ReferenceBootstrap;
using Bootstrap = TenderTool.ReferenceBootstrap.ReferenceBootstrap;

namespace TenderTool.Tests.Schemes;

public sealed class ReferenceBootstrapTests
{
    [Fact]
    public async Task PublishesValidatedSnapshotToMigratedDatabase()
    {
        var directory = CreateDirectory();
        try
        {
            var request = await CreateRequestAsync(directory);
            var result = await Bootstrap.ImportAsync(request, CancellationToken.None);
            Assert.Equal(1, result.Version);
            Assert.Equal(ReferenceDataImportOutcome.Published, result.Outcome);
            var options = new DbContextOptionsBuilder<ReferenceDataDbContext>()
                .UseSqlite($"Data Source={request.DatabasePath};Pooling=False").Options;
            await using var database = new ReferenceDataDbContext(options);
            Assert.Empty(await database.Database.GetPendingMigrationsAsync());
            Assert.Equal(1, await database.ReferenceDataVersions.CountAsync());
            Assert.Equal(1, await database.ReferenceDataAudits.CountAsync());
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task RefusesToOverwriteExistingDatabase()
    {
        var directory = CreateDirectory();
        try
        {
            var request = await CreateRequestAsync(directory);
            await File.WriteAllTextAsync(request.DatabasePath, "existing data");
            await Assert.ThrowsAsync<IOException>(() => Bootstrap.ImportAsync(request, CancellationToken.None));
            Assert.Equal("existing data", await File.ReadAllTextAsync(request.DatabasePath));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task RejectsInvalidChecksumBeforeCreatingDatabase()
    {
        var directory = CreateDirectory();
        try
        {
            var request = await CreateRequestAsync(directory);
            await File.WriteAllTextAsync(request.ChecksumPath, new string('0', 64));
            await Assert.ThrowsAsync<SchemeReferenceSnapshotException>(
                () => Bootstrap.ImportAsync(request, CancellationToken.None));
            Assert.False(File.Exists(request.DatabasePath));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static string CreateDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "tt-bootstrap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static async Task<BootstrapRequest> CreateRequestAsync(string directory)
    {
        var snapshotPath = Path.Combine(directory, "snapshot.json");
        var checksumPath = Path.Combine(directory, "snapshot.sha256");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(
            SchemeReferenceSnapshotFixture.CreateValidSnapshot(),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        await File.WriteAllBytesAsync(snapshotPath, bytes);
        await File.WriteAllTextAsync(checksumPath, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
        return new BootstrapRequest(snapshotPath, checksumPath, Path.Combine(directory, "reference.db"),
            "test-actor", "test bootstrap");
    }
}
