#nullable enable

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Schemes.Import;
using TenderTool.Infrastructure.Schemes.Import;
using TenderTool.Infrastructure.Schemes.Persistence;

namespace TenderTool.ReferenceBootstrap;

public static class ReferenceBootstrap
{
    public static async Task<ReferenceDataImportResult> ImportAsync(
        BootstrapRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.DatabasePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Reason);
        var verified = await SchemeReferenceSnapshotReader.ReadFromFilesAsync(
            request.SnapshotPath, request.ChecksumPath, cancellationToken);
        var validation = SchemeReferenceSnapshotValidator.Validate(verified.Snapshot);
        if (!validation.IsValid)
            throw new InvalidDataException("Reference snapshot validation failed: " + string.Join("; ", validation.Errors));

        cancellationToken.ThrowIfCancellationRequested();
        var path = Path.GetFullPath(request.DatabasePath);
        await using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false
        }.ToString();
        var options = new DbContextOptionsBuilder<ReferenceDataDbContext>().UseSqlite(connection).Options;
        await using var database = new ReferenceDataDbContext(options);
        await database.Database.MigrateAsync(cancellationToken);
        return await new EfSchemeReferenceImporter(database, TimeProvider.System).ImportAsync(
            validation.Snapshot!, verified.Sha256, request.Actor, request.Reason, cancellationToken);
    }
}
