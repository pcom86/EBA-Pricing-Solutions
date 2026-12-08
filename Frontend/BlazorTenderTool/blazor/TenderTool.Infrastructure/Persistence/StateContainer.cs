#nullable enable

using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;

namespace TenderTool.Infrastructure.Persistence;

internal sealed class StateContainer(MemberStore members)
{
    private const int CurrentVersion = 3;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public byte[] Create(
        StateContainerDocument envelope,
        JsonObject lineageIndex,
        IEnumerable<KeyValuePair<string, byte[]>> blobs)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, "state.json", JsonSerializer.SerializeToUtf8Bytes(envelope, JsonOptions));
            WriteEntry(archive, "lineage/index.json", Encoding.UTF8.GetBytes(lineageIndex.ToJsonString(JsonOptions)));
            foreach (var (name, data) in blobs)
            {
                WriteEntry(archive, name, data, CompressionLevel.NoCompression);
            }
        }

        return output.ToArray();
    }

    public OpenedContainer Open(byte[] data)
    {
        byte[]? stateBytes = null;
        try
        {
            var input = new MemoryStream(data, writable: false);
            var archive = new ZipArchive(input, ZipArchiveMode.Read);
            stateBytes = ReadEntry(archive, "state.json");
            var stateJson = new UTF8Encoding(false, true).GetString(stateBytes);
            using var parsed = JsonDocument.Parse(stateJson);
            var root = parsed.RootElement;
            ValidateVersion(ReadVersion(root));
            var envelope = JsonSerializer.Deserialize<StateContainerDocument>(stateJson, JsonOptions)
                ?? throw new JsonException("empty state document");
            envelope.ValidateMemberQuoteTypes();
            return new OpenedContainer(archive, envelope);
        }
        catch (Exception exception) when (IsContainerReadError(exception))
        {
            throw ReadFailure(exception, stateBytes?.Length ?? 0);
        }
    }

    public byte[] Read(OpenedContainer container, string name) =>
        ReadEntry(container.Archive, name);

    public async Task<List<StateContainerDocument.MemberEntry>> WriteMemberEntriesAsync(
        Quote quote,
        int quoteIndex,
        Dictionary<string, byte[]> blobs,
        CancellationToken cancellationToken)
    {
        var entries = new List<StateContainerDocument.MemberEntry>();
        for (var sheetIndex = 0; sheetIndex < quote.Members.MemberSheetNames.Count; sheetIndex++)
        {
            var sheet = quote.Members.MemberSheetNames[sheetIndex];
            var rows = quote.Members.GetSheetRows(sheet);
            var file = $"members/q{quoteIndex}_s{sheetIndex}.parquet";
            blobs.Add(file, await members.WriteAsync(rows, cancellationToken));
            entries.Add(new StateContainerDocument.MemberEntry
            {
                Quote = JsonSerializer.SerializeToElement(quoteIndex),
                Sheet = sheet,
                File = file,
                Rows = rows.Count
            });
        }

        return entries;
    }

    public async Task RestoreMemberEntriesAsync(
        OpenedContainer opened,
        AppState state,
        CancellationToken cancellationToken)
    {
        foreach (var entry in opened.Envelope.Members)
        {
            if (entry is null)
            {
                var cause = new InvalidOperationException(
                    "'NoneType' object is not subscriptable");
                throw new InvalidDataException(
                    "state_persistence: damaged container, member entry None "
                    + "(TypeError: 'NoneType' object is not subscriptable)",
                    cause);
            }

            await RestoreMemberEntryAsync(opened, state, entry, cancellationToken);
        }
    }

    private async Task RestoreMemberEntryAsync(
        OpenedContainer opened,
        AppState state,
        StateContainerDocument.MemberEntry entry,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<TenderTool.Domain.Rules.MemberRow> rows;
        try
        {
            rows = await members.ReadAsync(Read(opened, entry.File), cancellationToken);
        }
        catch (Exception exception) when (IsMemberReadError(exception))
        {
            throw DamagedMember(entry, exception);
        }

        if (rows.Count != entry.Rows)
        {
            throw new InvalidDataException(
                $"{entry.File} has {rows.Count} rows, expected {entry.Rows}");
        }

        RestoreMemberSheet(state, entry, rows);
    }

    private static void RestoreMemberSheet(
        AppState state,
        StateContainerDocument.MemberEntry entry,
        IReadOnlyList<TenderTool.Domain.Rules.MemberRow> rows)
    {
        if (entry.Quote.ValueKind == JsonValueKind.String)
        {
            var cause = new InvalidOperationException("list indices must be integers or slices, not str");
            throw DamagedMember(entry, cause, "TypeError", cause.Message);
        }

        var index = entry.Quote.GetInt32();
        var quoteIndex = index < 0 ? state.Quotes.Count + index : index;
        Quote quote;
        try
        {
            quote = state.Quotes[quoteIndex];
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw DamagedMember(entry, exception, "IndexError", "list index out of range");
        }

        try
        {
            quote.Members.SetSheetRows(entry.Sheet, rows);
        }
        catch (Exception exception) when (IsMemberReadError(exception))
        {
            throw DamagedMember(entry, exception);
        }
    }

    public static void ValidateVersion(int version)
    {
        if (version is 2 or CurrentVersion)
        {
            return;
        }

        throw UnsupportedVersion(version.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static void ValidateVersion(string version)
    {
        if (int.TryParse(version, out var parsed) && parsed is 2 or CurrentVersion)
        {
            return;
        }

        throw UnsupportedVersion(version);
    }

    private static InvalidDataException UnsupportedVersion(string version) =>
        new($"state_persistence: container format version {version} is not supported by this app (supports versions 2 and 3).");

    private static byte[] ReadEntry(ZipArchive archive, string name)
    {
        var entry = archive.GetEntry(name)
            ?? throw new KeyNotFoundException($"There is no item named '{name}' in the archive");
        using var input = entry.Open();
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    private static void WriteEntry(
        ZipArchive archive,
        string name,
        byte[] data,
        CompressionLevel compression = CompressionLevel.Optimal)
    {
        var entry = archive.CreateEntry(name, compression);
        using var stream = entry.Open();
        stream.Write(data);
    }

    private static string ReadVersion(JsonElement root)
    {
        if (!root.TryGetProperty("save_format_version", out var version))
        {
            return "None";
        }

        return version.ValueKind switch
        {
            JsonValueKind.Null => "None",
            JsonValueKind.String => PythonRepr(version.GetString() ?? string.Empty),
            JsonValueKind.True => "True",
            JsonValueKind.False => "False",
            _ => version.ToString()
        };
    }

    private static string PythonRepr(string value)
    {
        var quote = value.Contains('\'') && !value.Contains('"') ? '"' : '\'';
        var escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(quote.ToString(), $"\\{quote}", StringComparison.Ordinal);
        return $"{quote}{escaped}{quote}";
    }

    private static bool IsContainerReadError(Exception exception) =>
        exception is InvalidDataException or KeyNotFoundException or JsonException or IOException
            or DecoderFallbackException;

    private static InvalidDataException ReadFailure(Exception exception, int byteCount)
    {
        if (exception is InvalidDataException
            && exception.Message.StartsWith("state_persistence:", StringComparison.Ordinal))
        {
            return (InvalidDataException)exception;
        }

        var errorType = exception switch
        {
            InvalidDataException => "BadZipFile",
            KeyNotFoundException => "KeyError",
            JsonException => "JSONDecodeError",
            DecoderFallbackException => "UnicodeDecodeError",
            _ => "ValueError"
        };
        var message = exception switch
        {
            JsonException jsonError => StateContainerErrors.PythonJsonErrorMessage(jsonError),
            DecoderFallbackException decodeError => StateContainerErrors.PythonUtf8ErrorMessage(decodeError, byteCount),
            _ => exception.Message
        };
        return new InvalidDataException(
            $"state_persistence: not a readable save container ({errorType}: {message})",
            exception);
    }

    private static bool IsMemberReadError(Exception exception) =>
        exception is KeyNotFoundException or IndexOutOfRangeException or ArgumentOutOfRangeException
            or InvalidDataException or IOException or InvalidOperationException;

    private static InvalidDataException DamagedMember(
        StateContainerDocument.MemberEntry entry,
        Exception exception,
        string? errorType = null,
        string? errorMessage = null)
    {
        var message = errorMessage
            ?? (exception is KeyNotFoundException ? PythonRepr(exception.Message) : exception.Message);
        var quote = entry.Quote.ValueKind == JsonValueKind.String
            ? PythonRepr(entry.Quote.GetString()!)
            : entry.Quote.ToString();
        return new InvalidDataException(
            $"state_persistence: damaged container, member entry {{'quote': {quote}, 'sheet': '{entry.Sheet}', 'file': '{entry.File}', 'rows': {entry.Rows}}} ({errorType ?? MemberErrorType(exception)}: {message})",
            exception);
    }

    private static string MemberErrorType(Exception exception) => exception switch
    {
        KeyNotFoundException => "KeyError",
        InvalidDataException => "ValueError",
        _ => exception.GetType().Name
    };

    internal sealed record OpenedContainer(
        ZipArchive Archive,
        StateContainerDocument Envelope) : IDisposable
    {
        public void Dispose() => Archive.Dispose();
    }
}
