#nullable enable

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Parquet;
using Parquet.Schema;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;

namespace TenderTool.Infrastructure.Persistence;

public sealed class LineageStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly DataField<string> EventId = new("event_id"), QuoteDatasetId = new("quote_dataset_id"),
        SourceDatasetId = new("source_dataset_id"), Operation = new("operation"),
        PreviousValueJson = new("previous_value_json"), SuggestedValueJson = new("suggested_value_json"),
        FinalValueJson = new("final_value_json"), ChangeSource = new("change_source"),
        ChangedAt = new("changed_at"), MetadataJson = new("metadata_json");
    private static readonly DataField<string> SheetName = new("sheet_name", nullable: true),
        MemberRowId = new("member_row_id", nullable: true), FieldName = new("field_name", nullable: true),
        Decision = new("decision", nullable: true), SuggestionSource = new("suggestion_source", nullable: true),
        RuleVersion = new("rule_version", nullable: true), ModelVersion = new("model_version", nullable: true);
    private static readonly DataField<long> SchemaVersion = new("schema_version");
    private static readonly DataField<double> Confidence = new("confidence", nullable: true);

    private static readonly ParquetSchema ChangeSchema = new(EventId, SchemaVersion, QuoteDatasetId,
        SourceDatasetId, SheetName, MemberRowId, FieldName, Operation, PreviousValueJson, SuggestedValueJson,
        FinalValueJson, Decision, ChangeSource, SuggestionSource, RuleVersion, ModelVersion, Confidence, ChangedAt,
        MetadataJson);

    public async Task<byte[]> InitialRecordsToParquetBytesAsync(
        IEnumerable<MemberRowRecord>? records,
        CancellationToken cancellationToken = default)
    {
        var rows = (records ?? [])
            .Select(ToMemberRow)
            .ToArray();
        return await new MemberStore().WriteAsync(rows, cancellationToken);
    }

    public async Task<IReadOnlyList<MemberRowRecord>> InitialRecordsFromParquetBytesAsync(
        byte[] data,
        CancellationToken cancellationToken = default)
    {
        var rows = await ReadInitialRowsAsync(data, cancellationToken);
        return MemberLineage.CanonicalMemberRows(rows);
    }

    public async Task<string> InitialHashFromParquetBytesAsync(
        byte[] data,
        CancellationToken cancellationToken = default)
    {
        var rows = await ReadInitialRowsAsync(data, cancellationToken);
        return MemberLineage.HashMemberRows(rows);
    }

    public async Task<byte[]> ChangesToParquetBytesAsync(
        IEnumerable<JsonObject>? events,
        CancellationToken cancellationToken = default)
    {
        var records = (events ?? [])
            .Select(ToChangeRecord)
            .ToArray();
        using var output = new MemoryStream();
        await using (var writer = await ParquetWriter.CreateAsync(
                         ChangeSchema, output, cancellationToken: cancellationToken))
        {
            using var group = writer.CreateRowGroup();
            foreach (var field in ChangeSchema.DataFields)
            {
                await WriteChangeColumnAsync(group, field, records, cancellationToken);
            }
        }

        return output.ToArray();
    }

    public async Task<IReadOnlyList<JsonObject>> ChangesFromParquetBytesAsync(
        byte[] data,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var input = new MemoryStream(data, writable: false);
        await using var reader = await ParquetReader.CreateAsync(input, cancellationToken: cancellationToken);
        var unknown = reader.Schema.Fields.FirstOrDefault(field =>
            field is not DataField || !ChangeSchema.DataFields.Any(expected => expected.Name == field.Name));
        if (unknown is not null)
        {
            var name = unknown.Name.Length <= 128 && !unknown.Name.Any(character =>
                char.IsControl(character) || character is '/' or '\\') ? unknown.Name : "<invalid column name>";
            throw new ArgumentException($"lineage_store: unsupported change-event column '{name}'");
        }

        var fields = reader.Schema.DataFields;
        var available = fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
        var missing = ChangeSchema.DataFields
            .Select(field => field.Name)
            .Where(name => !available.Contains(name))
            .ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidDataException(
                "Lineage change parquet is missing columns: " + string.Join(", ", missing));
        }

        var output = new List<JsonObject>();
        for (var groupIndex = 0; groupIndex < reader.RowGroupCount; groupIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var group = reader.OpenRowGroupReader(groupIndex);
            var rows = Enumerable.Range(0, checked((int)group.RowCount))
                .Select(_ => new JsonObject())
                .ToArray();
            await ReadChangeColumnAsync(group, fields.Single(field => field.Name == "schema_version"), rows, cancellationToken);
            foreach (var field in fields.Where(field => field.Name != "schema_version"))
            {
                await ReadChangeColumnAsync(group, field, rows, cancellationToken);
            }

            output.AddRange(rows.Select(DecodeChangeRecord));
        }

        return output;
    }

    private static async Task<MemberLineageRow[]> ReadInitialRowsAsync(
        byte[] data,
        CancellationToken cancellationToken)
    {
        var rows = await new MemberStore().ReadAsync(data, cancellationToken);
        return rows.Select(ToLineageRow).ToArray();
    }

    private static MemberRow ToMemberRow(MemberRowRecord record) => new()
    {
        Name = record.Name, MemberId = record.MemberId, Gender = record.Gender, Dob = record.Dob,
        Salary = record.Salary, Status = record.Status, DateOfDisability = record.DateOfDisability,
        GlaCat = record.GlaCat, FcCat = record.FcCat, GipCat = record.GipCat, TipCat = record.TipCat,
        MaritalStatus = record.MaritalStatus, DobFlag = record.DobFlag, SalFlag = record.SalFlag,
        MasterFlag = record.MasterFlag, Comment = record.Comment,
        MemberRowId = record.MemberRowId ?? string.Empty,
        SourceRowNumber = record.SourceRowNumber.HasValue ? checked((int)record.SourceRowNumber.Value) : null,
        RowOrigin = record.RowOrigin ?? string.Empty, ParentMemberRowId = record.ParentMemberRowId ?? string.Empty,
        CategoryFlag = record.CategoryFlag, Nra = record.Nra, HccWaiver = record.HccWaiver, WaiverPct = record.WaiverPct
    };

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

    private static JsonObject ToChangeRecord(JsonObject change) => new()
    {
        ["event_id"] = JsonValue.Create(PythonStringOrEmpty(change["event_id"])),
        ["schema_version"] = JsonValue.Create(ToSchemaVersion(change["schema_version"])),
        ["quote_dataset_id"] = JsonValue.Create(PythonStringOrEmpty(change["quote_dataset_id"])),
        ["source_dataset_id"] = JsonValue.Create(PythonStringOrEmpty(change["source_dataset_id"])),
        ["sheet_name"] = JsonValue.Create(OptionalPythonString(change["sheet_name"])),
        ["member_row_id"] = JsonValue.Create(OptionalPythonString(change["member_row_id"])),
        ["field_name"] = JsonValue.Create(OptionalPythonString(change["field_name"])),
        ["operation"] = JsonValue.Create(PythonStringOrEmpty(change["operation"])),
        ["previous_value_json"] = JsonValue.Create(DumpJson(change["previous_value"])),
        ["suggested_value_json"] = JsonValue.Create(DumpJson(change["suggested_value"])),
        ["final_value_json"] = JsonValue.Create(DumpJson(change["final_value"])),
        ["decision"] = JsonValue.Create(OptionalPythonString(change["decision"])),
        ["change_source"] = JsonValue.Create(PythonStringOrEmpty(change["change_source"])),
        ["suggestion_source"] = JsonValue.Create(OptionalPythonString(change["suggestion_source"])),
        ["rule_version"] = JsonValue.Create(OptionalPythonString(change["rule_version"])),
        ["model_version"] = JsonValue.Create(OptionalPythonString(change["model_version"])),
        ["confidence"] = JsonValue.Create(change["confidence"] is null ? null : ToDouble(change["confidence"])),
        ["changed_at"] = JsonValue.Create(PythonStringOrEmpty(change["changed_at"])),
        ["metadata_json"] = JsonValue.Create(DumpJson(PythonTruthy(change["metadata"]) ? change["metadata"] : new JsonObject()))
    };

    private static string PythonStringOrEmpty(JsonNode? value) =>
        PythonTruthy(value) ? PythonString(value!) : string.Empty;

    private static string? OptionalPythonString(JsonNode? value) =>
        value is null ? null : PythonString(value);

    private static string PythonString(JsonNode value)
    {
        if (value is JsonValue jsonValue)
        {
            if (jsonValue.TryGetValue<string>(out var text)) return text;
            if (jsonValue.TryGetValue<bool>(out var boolean)) return boolean ? "True" : "False";
        }

        return value.ToJsonString(JsonOptions);
    }

    private static long ToSchemaVersion(JsonNode? value)
    {
        if (!PythonTruthy(value)) return MemberLineage.LineageSchemaVersion;
        var text = PythonString(value!);
        if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var version))
            version = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                ? checked((long)Math.Truncate(number))
                : throw new FormatException("Invalid change-event writer schema version.");
        return version == MemberLineage.LineageSchemaVersion ? version
            : throw new ArgumentException($"lineage_store: unsupported change-event writer schema version {version.ToString(CultureInfo.InvariantCulture)}");
    }

    private static double ToDouble(JsonNode? value)
    {
        if (value is JsonValue jsonValue && jsonValue.TryGetValue<bool>(out var boolean))
        {
            return boolean ? 1d : 0d;
        }

        return double.Parse(PythonString(value!), NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static bool PythonTruthy(JsonNode? value)
    {
        if (value is null) return false;
        if (value is JsonObject obj) return obj.Count > 0;
        if (value is JsonArray array) return array.Count > 0;
        if (value is JsonValue jsonValue)
        {
            if (jsonValue.TryGetValue<string>(out var text)) return text.Length > 0;
            if (jsonValue.TryGetValue<bool>(out var boolean)) return boolean;
        }

        return !double.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            || number != 0;
    }

    private static string DumpJson(JsonNode? value) =>
        (SortJson(value)?.ToJsonString(JsonOptions)) ?? "null";

    private static JsonNode? SortJson(JsonNode? value) => value switch
    {
        JsonObject obj => new JsonObject(obj.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => KeyValuePair.Create(pair.Key, SortJson(pair.Value)))),
        JsonArray array => new JsonArray(array.Select(SortJson).ToArray()),
        _ => value?.DeepClone()
    };

    private static Task WriteChangeColumnAsync(
        ParquetRowGroupWriter group,
        DataField field,
        IReadOnlyList<JsonObject> rows,
        CancellationToken cancellationToken)
    {
        if (field.Name == "schema_version")
        {
            var values = rows.Select(row => row[field.Name]!.GetValue<long>()).ToArray();
            return group.WriteAsync<long>(field, values.AsMemory(), cancellationToken: cancellationToken);
        }
        if (field.Name == "confidence")
        {
            var values = rows.Select(row => row[field.Name]?.GetValue<double>()).ToArray();
            return group.WriteAsync<double>(field, values.AsMemory(), cancellationToken: cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var text = rows.Select(row => row[field.Name]?.GetValue<string>()!).ToArray();
        return group.WriteAsync(field, text);
    }

    private static async Task ReadChangeColumnAsync(
        ParquetRowGroupReader group,
        DataField field,
        JsonObject[] rows,
        CancellationToken cancellationToken)
    {
        if (field.Name == "schema_version")
        {
            var values = new long?[rows.Length];
            await group.ReadAsync<long>(field, values.AsMemory(), cancellationToken: cancellationToken);
            foreach (var version in values)
                if (version != MemberLineage.LineageSchemaVersion)
                    throw new ArgumentException("lineage_store: unsupported change-event schema version "
                        + (version?.ToString(CultureInfo.InvariantCulture) ?? "null"));

            for (var index = 0; index < rows.Length; index++) rows[index][field.Name] = JsonValue.Create(values[index]);
            return;
        }
        if (field.Name == "confidence")
        {
            var values = new double?[rows.Length];
            await group.ReadAsync<double>(field, values.AsMemory(), cancellationToken: cancellationToken);
            for (var index = 0; index < rows.Length; index++) rows[index][field.Name] = JsonValue.Create(values[index]);
            return;
        }

        var text = new string?[rows.Length];
        await group.ReadAsync(field, text.AsMemory(), cancellationToken: cancellationToken);
        for (var index = 0; index < rows.Length; index++) rows[index][field.Name] = JsonValue.Create(text[index]);
    }

    private static JsonObject DecodeChangeRecord(JsonObject record) => new()
    {
        ["event_id"] = record["event_id"]?.DeepClone(),
        ["schema_version"] = record["schema_version"]?.DeepClone(),
        ["quote_dataset_id"] = record["quote_dataset_id"]?.DeepClone(),
        ["source_dataset_id"] = record["source_dataset_id"]?.DeepClone(),
        ["sheet_name"] = record["sheet_name"]?.DeepClone(),
        ["member_row_id"] = record["member_row_id"]?.DeepClone(),
        ["field_name"] = record["field_name"]?.DeepClone(),
        ["operation"] = record["operation"]?.DeepClone(),
        ["previous_value"] = LoadJson(record["previous_value_json"]),
        ["suggested_value"] = LoadJson(record["suggested_value_json"]),
        ["final_value"] = LoadJson(record["final_value_json"]),
        ["decision"] = record["decision"]?.DeepClone(),
        ["change_source"] = record["change_source"]?.DeepClone(),
        ["suggestion_source"] = record["suggestion_source"]?.DeepClone(),
        ["rule_version"] = record["rule_version"]?.DeepClone(),
        ["model_version"] = record["model_version"]?.DeepClone(),
        ["confidence"] = record["confidence"]?.DeepClone(),
        ["changed_at"] = record["changed_at"]?.DeepClone(),
        ["metadata"] = MetadataValue(LoadJson(record["metadata_json"]))
    };

    private static JsonNode? LoadJson(JsonNode? value)
    {
        var text = value?.GetValue<string>();
        return string.IsNullOrEmpty(text) ? null : JsonNode.Parse(text);
    }

    private static JsonNode MetadataValue(JsonNode? value) =>
        PythonTruthy(value) ? value!.DeepClone() : new JsonObject();
}
