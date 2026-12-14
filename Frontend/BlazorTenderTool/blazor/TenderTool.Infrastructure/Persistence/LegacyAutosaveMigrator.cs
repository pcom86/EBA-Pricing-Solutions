#nullable enable

using System.Buffers.Binary;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using TenderTool.Infrastructure.PricingApi;

namespace TenderTool.Infrastructure.Persistence;

public sealed record AutosaveMigrationResult(int ImportedCount, bool AlreadyComplete);

public sealed class LegacyAutosaveMigrator(
    IPricingApiClient api,
    int maximumSnapshotBytes)
{
    public async Task<AutosaveMigrationResult> MigrateAsync(
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        try
        {
            _ = File.GetAttributes(sourcePath);
        }
        catch (FileNotFoundException)
        {
            return new AutosaveMigrationResult(0, AlreadyComplete: false);
        }
        catch (DirectoryNotFoundException)
        {
            return new AutosaveMigrationResult(0, AlreadyComplete: false);
        }

        var sourceFingerprint = await ReadAndProcessAsync(
            sourcePath,
            static (_, _) => Task.CompletedTask,
            cancellationToken);
        if (await api.IsLegacyAutosaveMigrationCompleteAsync(
                sourceFingerprint, cancellationToken))
        {
            return new AutosaveMigrationResult(0, AlreadyComplete: true);
        }

        var importedCount = 0;
        var importedFingerprint = await ReadAndProcessAsync(
            sourcePath,
            async (row, token) =>
            {
                var result = await api.ImportLegacyAutosaveAsync(
                    new LegacyAutosaveImportRequest(
                        row.WorkspaceId,
                        row.Version,
                        row.SavedAtTicks,
                        row.LeaseUntilTicks,
                        Convert.ToBase64String(row.Snapshot)),
                    token);
                if (result.Imported)
                {
                    importedCount++;
                }
            },
            cancellationToken);

        if (!string.Equals(sourceFingerprint, importedFingerprint, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "The legacy autosave database changed during migration. "
                + "The source was left intact; stop the old Blazor app and retry.");
        }

        await api.CompleteLegacyAutosaveMigrationAsync(sourceFingerprint, cancellationToken);
        return new AutosaveMigrationResult(importedCount, AlreadyComplete: false);
    }

    private async Task<string> ReadAndProcessAsync(
        string sourcePath,
        Func<LegacyAutosaveRow, CancellationToken, Task> process,
        CancellationToken cancellationToken)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = sourcePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using (var tableCommand = connection.CreateCommand())
        {
            tableCommand.CommandText =
                "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'Autosaves'";
            if (await tableCommand.ExecuteScalarAsync(cancellationToken) is null)
            {
                throw new InvalidDataException(
                    $"The legacy autosave database at '{sourcePath}' has no Autosaves table.");
            }
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long rowCount = 0;
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT WorkspaceId, Version, SavedAtTicks, LeaseUntilTicks, Snapshot
            FROM Autosaves
            ORDER BY WorkspaceId
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new LegacyAutosaveRow(
                ReadWorkspaceId(reader.GetValue(0)),
                reader.GetInt64(1),
                reader.GetInt64(2),
                reader.GetInt64(3),
                reader.GetFieldValue<byte[]>(4));
            if (row.Snapshot.Length > maximumSnapshotBytes)
            {
                throw new InvalidDataException(
                    $"Legacy autosave '{row.WorkspaceId}' exceeds the configured size limit.");
            }

            AppendRow(hash, row);
            await process(row, cancellationToken);
            rowCount++;
        }

        AppendInt64(hash, rowCount);
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static Guid ReadWorkspaceId(object value) =>
        value switch
        {
            string text => Guid.Parse(text),
            byte[] bytes when bytes.Length == 16 => new Guid(bytes),
            _ => throw new InvalidDataException("A legacy autosave has an invalid workspace ID."),
        };

    private static void AppendRow(IncrementalHash hash, LegacyAutosaveRow row)
    {
        hash.AppendData(row.WorkspaceId.ToByteArray());
        AppendInt64(hash, row.Version);
        AppendInt64(hash, row.SavedAtTicks);
        AppendInt64(hash, row.LeaseUntilTicks);
        AppendInt64(hash, row.Snapshot.Length);
        hash.AppendData(row.Snapshot);
    }

    private static void AppendInt64(IncrementalHash hash, long value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        hash.AppendData(bytes);
    }

    private sealed record LegacyAutosaveRow(
        Guid WorkspaceId,
        long Version,
        long SavedAtTicks,
        long LeaseUntilTicks,
        byte[] Snapshot);
}
