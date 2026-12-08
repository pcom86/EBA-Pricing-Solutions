#nullable enable

using System.Text.Encodings.Web;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;

namespace TenderTool.Infrastructure.Persistence;

public sealed class StatePersistence
{
    private static readonly byte[] ZipMagic = [0x50, 0x4B, 0x03, 0x04];
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly StatePersistenceMapper _mapper;
    private readonly StateContainer _container;
    private readonly StateLineagePersistence _lineage;

    public StatePersistence(ProductRegistry? products = null)
    {
        _mapper = new StatePersistenceMapper(products);
        _container = new StateContainer(new MemberStore());
        _lineage = new StateLineagePersistence(_container, new LineageStore());
    }

    public StateDocument SaveStateToDocument(AppState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return _mapper.ToDocument(state);
    }

    public AppState LoadStateFromDocument(StateDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        ValidateVersion(document.SaveFormatVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (document.Payload is null)
        {
            throw new InvalidDataException("state_persistence: saved document has no payload.");
        }

        return _mapper.ToState(document.Payload);
    }

    public string SaveStateJson(AppState state) =>
        JsonSerializer.Serialize(SaveStateToDocument(state), JsonOptions);

    public async Task<byte[]> SaveStateBytesAsync(
        AppState state,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        var saved = await _lineage.PrepareSaveAsync(
            state, _mapper.ToDocument(state).Payload, cancellationToken);
        return _container.Create(saved.Envelope, saved.LineageIndex, saved.Blobs);
    }

    public async Task<AppState> LoadStateBytesAsync(
        byte[] data,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var opened = _container.Open(data);
        var state = DeserializeContainerState(opened.Envelope.Payload);
        await _lineage.RestoreAsync(
            _container, opened, state, opened.Envelope.SaveFormatVersion, cancellationToken);
        return state;
    }

    public Task<AppState> LoadStateAnyAsync(
        byte[] data,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsContainer(data))
        {
            return LoadStateBytesAsync(data, cancellationToken);
        }

        var text = DecodeUtf8(data);
        using var parsed = JsonDocument.Parse(text);
        var root = parsed.RootElement;
        if (IsLegacyPythonJson(root))
        {
            ValidateVersion(ReadVersion(root));
            return Task.FromResult(
                LegacyPythonStateAdapter.ReadState(root.GetProperty("payload"), _mapper));
        }

        return Task.FromResult(LoadStateJson(text));
    }

    public AppState LoadStateJson(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var parsed = JsonDocument.Parse(text);
        if (parsed.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("state_persistence: saved document must be a JSON object.");
        }

        var root = parsed.RootElement;
        ValidateVersion(ReadVersion(root));
        ValidatePayloadShape(root);
        var document = JsonSerializer.Deserialize<StateDocument>(text, JsonOptions)
            ?? throw new InvalidDataException("state_persistence: saved document is empty.");
        if (document.Payload is null)
        {
            throw new InvalidDataException("state_persistence: saved document has no payload.");
        }

        return _mapper.ToState(document.Payload);
    }

    private static string DecodeUtf8(byte[] data)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(data);
        }
        catch (DecoderFallbackException exception)
        {
            var message = StateContainerErrors.PythonUtf8ErrorMessage(exception, data.Length);
            var bytesUnknown = exception.BytesUnknown;
            if (bytesUnknown is null)
            {
                throw new InvalidOperationException(
                    "The UTF-8 decoder did not report invalid bytes.", exception);
            }

            throw new DecoderFallbackException(message, bytesUnknown, exception.Index);
        }
    }

    private static bool IsLegacyPythonJson(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("payload", out var payload)
        && payload.ValueKind == JsonValueKind.Object
        && payload.TryGetProperty("__dataclass__", out _);

    private static void ValidatePayloadShape(JsonElement root)
    {
        if (root.TryGetProperty("payload", out var payload)
            && payload.ValueKind == JsonValueKind.Object
            && !payload.EnumerateObject().Any())
        {
            throw new InvalidDataException(
                "state_persistence: malformed dict in saved file: {}");
        }
    }

    private AppState DeserializeContainerState(JsonElement payload)
    {
        if (payload.ValueKind == JsonValueKind.Undefined)
        {
            throw new KeyNotFoundException("'payload'");
        }

        if (payload.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("state_persistence: saved container has no payload.");
        }

        if (payload.TryGetProperty("__dataclass__", out _))
        {
            return LegacyPythonStateAdapter.ReadState(payload, _mapper);
        }

        var document = JsonSerializer.Deserialize<StateDocument.AppStateDocument>(
            payload.GetRawText(), JsonOptions)
            ?? throw new InvalidDataException("state_persistence: saved container has no payload.");
        return _mapper.ToState(document);
    }

    public static bool IsContainer(ReadOnlySpan<byte> data) =>
        data.Length >= ZipMagic.Length && data[..ZipMagic.Length].SequenceEqual(ZipMagic);

    private static void ValidateVersion(string version)
    {
        if (!int.TryParse(version, out var parsedVersion)
            || parsedVersion != StateDocument.CurrentVersion)
        {
            throw new InvalidDataException(
                $"state_persistence: save file format version {version} is not supported "
                + $"by this app version (expects {StateDocument.CurrentVersion}).");
        }
    }

    private static string ReadVersion(JsonElement root)
    {
        if (!root.TryGetProperty("save_format_version", out var version))
        {
            return "None";
        }

        return version.ValueKind switch
        {
            JsonValueKind.String => PythonRepr(version.GetString() ?? string.Empty),
            JsonValueKind.Null => "None",
            JsonValueKind.True => "True",
            JsonValueKind.False => "False",
            JsonValueKind.Object or JsonValueKind.Array => PythonRepr(version),
            _ => version.ToString()
        };
    }

    private static string PythonRepr(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.Object => "{" + string.Join(", ",
                value.EnumerateObject().Select(pair =>
                    $"{PythonRepr(pair.Name)}: {PythonRepr(pair.Value)}")) + "}",
            JsonValueKind.Array => "[" + string.Join(", ",
                value.EnumerateArray().Select(PythonRepr)) + "]",
            JsonValueKind.String => PythonRepr(value.GetString() ?? string.Empty),
            JsonValueKind.Null => "None",
            JsonValueKind.True => "True",
            JsonValueKind.False => "False",
            _ => value.ToString()
        };

    private static string PythonRepr(string value)
    {
        var quote = value.Contains('\'') && !value.Contains('"') ? '"' : '\'';
        var escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(quote.ToString(), $"\\{quote}", StringComparison.Ordinal);
        return $"{quote}{escaped}{quote}";
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = true
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
        return options;
    }
}
