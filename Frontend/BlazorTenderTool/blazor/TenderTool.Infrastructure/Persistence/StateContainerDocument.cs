#nullable enable

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Quotes;

namespace TenderTool.Infrastructure.Persistence;

internal sealed record StateContainerDocument
{
    [JsonPropertyName("save_format_version")]
    public int SaveFormatVersion { get; init; }

    [JsonPropertyName("payload")]
    public JsonElement Payload { get; init; }

    [JsonPropertyName("members")]
    public List<MemberEntry> Members { get; init; } = [];

    public void ValidateMemberQuoteTypes()
    {
        foreach (var entry in Members)
        {
            if (entry is null)
            {
                continue;
            }

            var quote = entry.Quote;
            if ((quote.ValueKind == JsonValueKind.Number && quote.TryGetInt32(out _))
                || quote.ValueKind == JsonValueKind.String)
            {
                continue;
            }

            throw new JsonException("Invalid member quote index.");
        }
    }

    public static JsonObject NewLineageIndex() => new()
    {
        ["schema_version"] = 1,
        ["initial_datasets"] = new JsonArray(),
        ["quote_lineage"] = new JsonArray()
    };

    public static void AddInitialMetadata(JsonObject index, JsonObject snapshot, string file)
    {
        var metadata = (JsonObject)snapshot.DeepClone();
        metadata.Remove("rows");
        metadata["file"] = JsonValue.Create(file);
        index["initial_datasets"]!.AsArray().Add(metadata);
    }

    public static JsonObject MetadataWithoutFile(JsonObject metadata)
    {
        var snapshot = (JsonObject)metadata.DeepClone();
        snapshot.Remove("file");
        return snapshot;
    }

    public static void AddQuoteLineage(
        JsonObject index,
        int quoteIndex,
        QuoteLineage lineage,
        string? initialFile,
        string changesFile)
    {
        index["quote_lineage"]!.AsArray().Add(new JsonObject
        {
            ["quote"] = quoteIndex,
            ["source_dataset_id"] = lineage.SourceDatasetId,
            ["quote_dataset_id"] = lineage.QuoteDatasetId,
            ["derived_from_dataset_id"] = lineage.DerivedFromDatasetId,
            ["lineage_status"] = lineage.LineageStatus,
            ["created_at"] = lineage.CreatedAt,
            ["initial_file"] = initialFile,
            ["changes_file"] = changesFile,
            ["change_count"] = lineage.Changes.Count,
            ["final_snapshot"] = lineage.FinalSnapshot?.DeepClone()
        });
    }

    public static void StripExternalData(JsonObject payload, int quoteIndex, QuoteLineage lineage)
    {
        var quote = payload["quotes"]!.AsArray()[quoteIndex]!.AsObject();
        var members = quote["members"]!.AsObject();
        members["sheets"] = new JsonArray();
        members["lineage"] = new JsonObject
        {
            ["schema_version"] = 1,
            ["source_dataset_id"] = lineage.SourceDatasetId,
            ["quote_dataset_id"] = lineage.QuoteDatasetId,
            ["derived_from_dataset_id"] = lineage.DerivedFromDatasetId,
            ["lineage_status"] = lineage.LineageStatus,
            ["created_at"] = lineage.CreatedAt,
            ["initial_snapshot"] = null,
            ["changes"] = new JsonArray(),
            ["final_snapshot"] = lineage.FinalSnapshot?.DeepClone()
        };
    }

    public static void CaptureAndVerifyFinal(Quote quote, int quoteIndex, QuoteLineage lineage)
    {
        var book = MemberBookFor(quote);
        var capture = new QuoteLineage
        {
            SchemaVersion = lineage.SchemaVersion,
            SourceDatasetId = lineage.SourceDatasetId,
            QuoteDatasetId = lineage.QuoteDatasetId,
            DerivedFromDatasetId = lineage.DerivedFromDatasetId,
            LineageStatus = lineage.LineageStatus,
            CreatedAt = lineage.CreatedAt
        };
        lineage.FinalSnapshot = MemberLineage.CaptureFinalSnapshot(capture, book);
        if (!MemberLineage.VerifyFinalSnapshot(lineage, book))
        {
            throw new InvalidDataException(
                $"state_persistence: quote {quoteIndex} Final snapshot failed verification before save");
        }

        if (!MemberLineage.VerifyChangeEvents(lineage))
        {
            throw new InvalidDataException(
                $"state_persistence: quote {quoteIndex} has an invalid member-lineage event stream");
        }
    }

    public static string RequiredString(JsonObject value, string key) =>
        value[key]?.GetValue<string>()
        ?? throw new InvalidDataException($"missing required lineage field '{key}'");

    public static string? OptionalString(JsonObject value, string key) =>
        value[key] is JsonValue json && json.TryGetValue<string>(out var text) ? text : null;

    public static JsonObject ReadLineageIndex(
        StateContainer container,
        StateContainer.OpenedContainer opened)
    {
        JsonObject index;
        try
        {
            index = JsonNode.Parse(container.Read(opened, "lineage/index.json")) as JsonObject
                ?? throw new JsonException("lineage index is not an object");
        }
        catch (Exception exception) when (
            exception is KeyNotFoundException or JsonException or InvalidDataException)
        {
            throw new InvalidDataException("state_persistence: unreadable lineage index");
        }

        var schemaNode = index["schema_version"];
        var supportedSchema = schemaNode is JsonValue schemaValue
            && schemaValue.TryGetValue<int>(out var schema)
            && schema == 1;
        if (!supportedSchema)
        {
            throw new InvalidDataException(
                "state_persistence: invalid lineage index schema_version; supported version is 1");
        }

        foreach (var key in new[] { "initial_datasets", "quote_lineage" })
            if (index[key] is not JsonArray)
                throw new InvalidDataException($"state_persistence: invalid lineage index field '{key}': expected array");

        return index;
    }

    public static QuoteLineage RestoreQuoteLineage(
        JsonObject entry,
        JsonObject? initial,
        IReadOnlyList<JsonObject> changes)
    {
        var lineage = new QuoteLineage
        {
            SchemaVersion = 1,
            SourceDatasetId = RequiredString(entry, "source_dataset_id"),
            QuoteDatasetId = RequiredString(entry, "quote_dataset_id"),
            DerivedFromDatasetId = OptionalString(entry, "derived_from_dataset_id"),
            LineageStatus = OptionalString(entry, "lineage_status"),
            CreatedAt = RequiredString(entry, "created_at"),
            InitialSnapshot = initial?.DeepClone(),
            FinalSnapshot = entry["final_snapshot"]?.DeepClone()
        };
        foreach (var change in changes)
        {
            lineage.Changes.Add((JsonObject)change.DeepClone());
        }

        return lineage;
    }

    public static InvalidDataException DamagedLineage(Exception exception) =>
        new("state_persistence: damaged version-3 lineage entry"
            + (exception.Message.StartsWith("change-event integrity failed after restore", StringComparison.Ordinal)
                ? ": change-event integrity failed" : string.Empty));

    public static bool IsRestoreError(Exception exception) =>
        exception is KeyNotFoundException or IndexOutOfRangeException or ArgumentOutOfRangeException
            or InvalidDataException or JsonException or IOException or FormatException or InvalidOperationException;

    public static Dictionary<string, IEnumerable<MemberLineageRow?>> MemberBookFor(Quote quote) =>
        quote.Members.MemberSheetNames.ToDictionary(
            name => name,
            name => quote.Members.GetSheetRows(name)
                .Select(row => (MemberLineageRow?)ToLineageRow(row)).AsEnumerable(),
            StringComparer.Ordinal);

    private static MemberLineageRow ToLineageRow(MemberRow row) => new()
    {
        Name = row.Name, MemberId = row.MemberId, Gender = row.Gender, Dob = row.Dob,
        Salary = row.Salary, Status = row.Status, DateOfDisability = row.DateOfDisability,
        GlaCat = row.GlaCat, FcCat = row.FcCat, GipCat = row.GipCat, TipCat = row.TipCat,
        MaritalStatus = row.MaritalStatus, DobFlag = row.DobFlag, SalFlag = row.SalFlag,
        MasterFlag = row.MasterFlag, Comment = row.Comment, MemberRowId = row.MemberRowId,
        SourceRowNumber = row.SourceRowNumber, RowOrigin = row.RowOrigin,
        ParentMemberRowId = row.ParentMemberRowId, CategoryFlag = row.CategoryFlag, Nra = row.Nra,
        HccWaiver = row.HccWaiver, WaiverPct = row.WaiverPct
    };

    internal sealed record MemberEntry
    {
        [JsonPropertyName("quote")]
        public JsonElement Quote { get; init; } = JsonSerializer.SerializeToElement(0);

        [JsonPropertyName("sheet")]
        public string Sheet { get; init; } = string.Empty;

        [JsonPropertyName("file")]
        public string File { get; init; } = string.Empty;

        [JsonPropertyName("rows")]
        public int Rows { get; init; }
    }

    internal sealed record LineageIndex
    {
        [JsonPropertyName("schema_version")]
        public int SchemaVersion { get; init; }

        [JsonPropertyName("initial_datasets")]
        public List<InitialDataset> InitialDatasets { get; init; } = [];

        [JsonPropertyName("quote_lineage")]
        public List<QuoteLineageEntry> QuoteLineage { get; init; } = [];
    }

    internal sealed record InitialDataset
    {
        [JsonPropertyName("file")]
        public string File { get; init; } = string.Empty;

        [JsonPropertyName("source_dataset_id")]
        public string SourceDatasetId { get; init; } = string.Empty;

        [JsonPropertyName("initial_hash")]
        public string InitialHash { get; init; } = string.Empty;

        [JsonExtensionData]
        public Dictionary<string, JsonElement> Metadata { get; init; } = [];
    }

    internal sealed record QuoteLineageEntry
    {
        [JsonPropertyName("quote")]
        public int Quote { get; init; }

        [JsonPropertyName("source_dataset_id")]
        public string? SourceDatasetId { get; init; }

        [JsonPropertyName("quote_dataset_id")]
        public string? QuoteDatasetId { get; init; }

        [JsonPropertyName("derived_from_dataset_id")]
        public string? DerivedFromDatasetId { get; init; }

        [JsonPropertyName("lineage_status")]
        public string? LineageStatus { get; init; }

        [JsonPropertyName("created_at")]
        public string? CreatedAt { get; init; }

        [JsonPropertyName("initial_file")]
        public string? InitialFile { get; init; }

        [JsonPropertyName("changes_file")]
        public string ChangesFile { get; init; } = string.Empty;

        [JsonPropertyName("change_count")]
        public int ChangeCount { get; init; }

        [JsonPropertyName("final_snapshot")]
        public JsonElement? FinalSnapshot { get; init; }
    }
}
