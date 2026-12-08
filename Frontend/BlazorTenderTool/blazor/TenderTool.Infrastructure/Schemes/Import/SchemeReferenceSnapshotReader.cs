#nullable enable

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TenderTool.Application.Schemes.Import;

namespace TenderTool.Infrastructure.Schemes.Import;

/// <summary>
/// Reads a Scheme reference-data snapshot only after its SHA-256 has been verified against
/// the sidecar. Deserialization never runs on unverified bytes.
/// </summary>
public static class SchemeReferenceSnapshotReader
{
    public const int MaxSnapshotBytes = 1024 * 1024;

    private const int MaxChecksumFileBytes = 256;
    private const int MaxJsonDepth = 16;

    public static async Task<VerifiedSchemeReferenceSnapshot> ReadFromFilesAsync(
        string snapshotPath,
        string checksumPath,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(checksumPath);

        var checksumBytes = await ReadBoundedBytesAsync(
            checksumPath,
            MaxChecksumFileBytes,
            cancellationToken);

        var snapshotBytes = await ReadBoundedBytesAsync(
            snapshotPath,
            MaxSnapshotBytes,
            cancellationToken);

        return Verify(snapshotBytes, Encoding.UTF8.GetString(checksumBytes));
    }

    /// <summary>
    /// Verifies the bytes against the sidecar text, then binds them to the typed contract.
    /// </summary>
    public static VerifiedSchemeReferenceSnapshot Verify(
        byte[] snapshotBytes,
        string checksumFileText)
    {
        ArgumentNullException.ThrowIfNull(snapshotBytes);
        ArgumentNullException.ThrowIfNull(checksumFileText);

        if (snapshotBytes.Length == 0)
        {
            throw new SchemeReferenceSnapshotException("The snapshot file is empty.");
        }

        if (snapshotBytes.Length > MaxSnapshotBytes)
        {
            throw new SchemeReferenceSnapshotException(
                $"The snapshot exceeds the {MaxSnapshotBytes} byte limit.");
        }

        var expectedChecksum = ParseChecksumFile(checksumFileText);
        var actualChecksum = Convert.ToHexString(SHA256.HashData(snapshotBytes)).ToLowerInvariant();

        if (!string.Equals(expectedChecksum, actualChecksum, StringComparison.Ordinal))
        {
            throw new SchemeReferenceSnapshotException(
                "The snapshot checksum does not match the sidecar checksum.");
        }

        EnsureNoDuplicateNamesAndKnownVersion(snapshotBytes);

        SchemeReferenceSnapshot? snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<SchemeReferenceSnapshot>(
                snapshotBytes,
                CreateSerializerOptions());
        }
        catch (JsonException exception)
        {
            throw new SchemeReferenceSnapshotException(
                "The snapshot is malformed or contains unknown or missing fields.",
                exception);
        }

        if (snapshot is null)
        {
            throw new SchemeReferenceSnapshotException("The snapshot is empty.");
        }

        return new VerifiedSchemeReferenceSnapshot(snapshot, actualChecksum);
    }

    internal static string ParseChecksumFile(string checksumFileText)
    {
        var token = checksumFileText
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();

        if (token is null || token.Length != 64 || !token.All(IsLowerHex))
        {
            throw new SchemeReferenceSnapshotException(
                "The checksum file does not contain a lowercase SHA-256 hex digest.");
        }

        return token;
    }

    private static bool IsLowerHex(char value) =>
        value is >= '0' and <= '9' or >= 'a' and <= 'f';

    private static JsonSerializerOptions CreateSerializerOptions() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = MaxJsonDepth,
    };

    /// <summary>
    /// System.Text.Json keeps the last value of a duplicated property, so the DOM is checked
    /// first. It also confirms the explicitly supported schema version before binding.
    /// </summary>
    private static void EnsureNoDuplicateNamesAndKnownVersion(byte[] snapshotBytes)
    {
        try
        {
            using var document = JsonDocument.Parse(
                snapshotBytes,
                new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = MaxJsonDepth,
                    AllowTrailingCommas = false,
                });

            RejectDuplicateNames(document.RootElement, depth: 0);

            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("schemaVersion", out var versionElement) ||
                versionElement.ValueKind != JsonValueKind.Number ||
                !versionElement.TryGetInt32(out var version) ||
                version != SchemeReferenceSnapshot.SupportedSchemaVersion)
            {
                throw new SchemeReferenceSnapshotException(
                    $"Only schema version {SchemeReferenceSnapshot.SupportedSchemaVersion} is supported.");
            }
        }
        catch (JsonException exception)
        {
            throw new SchemeReferenceSnapshotException("The snapshot is not valid JSON.", exception);
        }
    }

    private static void RejectDuplicateNames(JsonElement element, int depth)
    {
        if (depth > MaxJsonDepth)
        {
            throw new SchemeReferenceSnapshotException("The snapshot is nested too deeply.");
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name))
                    {
                        throw new SchemeReferenceSnapshotException(
                            $"The snapshot contains a duplicate property '{property.Name}'.");
                    }

                    RejectDuplicateNames(property.Value, depth + 1);
                }

                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    RejectDuplicateNames(item, depth + 1);
                }

                break;
        }
    }

    private static async Task<byte[]> ReadBoundedBytesAsync(
        string path,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);

        if (stream.Length > maxBytes)
        {
            throw new SchemeReferenceSnapshotException(
                $"The file '{Path.GetFileName(path)}' exceeds the {maxBytes} byte limit.");
        }

        var buffer = new byte[stream.Length];
        await stream.ReadExactlyAsync(buffer, cancellationToken);
        return buffer;
    }
}
