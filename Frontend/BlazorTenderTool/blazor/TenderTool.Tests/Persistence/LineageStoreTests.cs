#nullable enable

using System.Text.Json;
using System.Text.Json.Nodes;
using Parquet;
using Parquet.Schema;
using TenderTool.Domain.Core;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class LineageStoreTests
{
    [Fact]
    public async Task InitialParquetReturnsCanonicalSubstantiveRowsAndHash()
    {
        var source = new[]
        {
            MemberRecord("Member", "0012345678901"),
            BlankMemberRecord()
        };
        var store = new LineageStore();
        var bytes = await store.InitialRecordsToParquetBytesAsync(source);

        var rows = await store.InitialRecordsFromParquetBytesAsync(bytes);
        var hash = await store.InitialHashFromParquetBytesAsync(bytes);

        var expected = new MemberLineageRow
        {
            Name = "Member",
            MemberId = "0012345678901",
            Gender = "F",
            Dob = "1980-01-02",
            Salary = 1234.5,
            Status = "A",
            GlaCat = 1000,
            MemberRowId = "row-1",
            SourceRowNumber = 1,
            RowOrigin = "csv_import"
        };
        Assert.Single(rows);
        Assert.Equal("Member", rows[0].Name);
        Assert.Equal("0012345678901", rows[0].MemberId);
        Assert.Equal(MemberLineage.HashMemberRows([expected]), hash);
    }

    [Fact]
    public async Task ChangeSchemaHasOrderedColumnsAndNullableTypes()
    {
        var bytes = await new LineageStore().ChangesToParquetBytesAsync([]);
        using var input = new MemoryStream(bytes, writable: false);
        await using var reader = await ParquetReader.CreateAsync(input);
        var fields = reader.Schema.DataFields;

        Assert.Equal(
            [
                "event_id", "schema_version", "quote_dataset_id", "source_dataset_id", "sheet_name",
                "member_row_id", "field_name", "operation", "previous_value_json", "suggested_value_json",
                "final_value_json", "decision", "change_source", "suggestion_source", "rule_version",
                "model_version", "confidence", "changed_at", "metadata_json"
            ],
            fields.Select(field => field.Name));
        Assert.Equal(typeof(long), fields[1].ClrType);
        Assert.Equal(typeof(double), fields[16].ClrType);
        Assert.True(fields[16].IsNullable);
        Assert.True(fields[4].IsNullable);
        Assert.True(fields[15].IsNullable);
    }

    [Fact]
    public async Task ChangesRoundTripDefaultsOptionalValuesAndCanonicalJson()
    {
        var first = new JsonObject
        {
            ["event_id"] = "e1",
            ["quote_dataset_id"] = "q1",
            ["source_dataset_id"] = "s1",
            ["operation"] = "cell_change",
            ["previous_value"] = new JsonObject { ["z"] = 1, ["a"] = "é" },
            ["final_value"] = new JsonArray(2, 3),
            ["metadata"] = new JsonObject { ["z"] = true, ["a"] = 2 }
        };
        var second = new JsonObject
        {
            ["event_id"] = "e2",
            ["schema_version"] = 1,
            ["quote_dataset_id"] = "q1",
            ["source_dataset_id"] = "s1",
            ["operation"] = "row_added",
            ["change_source"] = 8,
            ["confidence"] = 0.75
        };
        var store = new LineageStore();
        var bytes = await store.ChangesToParquetBytesAsync([first, second]);
        var rows = await store.ChangesFromParquetBytesAsync(bytes);

        Assert.Equal(2, rows.Count);
        Assert.Equal("e1", rows[0]["event_id"]!.GetValue<string>());
        Assert.Equal("e2", rows[1]["event_id"]!.GetValue<string>());
        Assert.Equal(1, rows[0]["schema_version"]!.GetValue<long>());
        Assert.Equal("é", rows[0]["previous_value"]!["a"]!.GetValue<string>());
        Assert.Equal(1, rows[0]["previous_value"]!["z"]!.GetValue<int>());
        Assert.Null(rows[0]["sheet_name"]);
        Assert.Equal(JsonValueKind.Object, JsonDocument.Parse(rows[0]["metadata"]!.ToJsonString()).RootElement.ValueKind);
        Assert.Equal("{}", rows[1]["metadata"]!.ToJsonString());
        Assert.Equal("8", rows[1]["change_source"]!.GetValue<string>());
        Assert.Equal(0.75, rows[1]["confidence"]!.GetValue<double>());

        using var input = new MemoryStream(bytes, writable: false);
        await using var reader = await ParquetReader.CreateAsync(input);
        using var group = reader.OpenRowGroupReader(0);
        var encoded = new string?[2];
        await group.ReadAsync(
            reader.Schema.DataFields.Single(field => field.Name == "previous_value_json"),
            encoded.AsMemory());
        Assert.Equal("{\"a\":\"é\",\"z\":1}", encoded[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WriterRejectsUnsupportedVersionsBeforeDestinationChanges(bool mixed)
    {
        var store = new LineageStore();
        var events = mixed ? new[] { SyntheticEvent(1), SyntheticEvent(99) } : new[] { SyntheticEvent(99) };
        events[^1]["member_row_id"] = "SYNTHETIC_MEMBER_ID";
        events[^1]["suggested_value"] = "SUGGESTED_EVENT_VALUE";
        events[^1]["final_value"] = "FINAL_EVENT_VALUE";
        using var destination = new MemoryStream();
        await destination.WriteAsync(new byte[] { 1, 2, 3 });
        var error = await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            var bytes = await store.ChangesToParquetBytesAsync(events);
            await destination.WriteAsync(bytes);
        });
        Assert.Contains("99", error.Message);
        Assert.Contains("writer", error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_EVENT_VALUE", error.ToString());
        Assert.DoesNotContain("ADJACENT_EVENT_VALUE", error.ToString());
        Assert.DoesNotContain("SYNTHETIC_MEMBER_ID", error.ToString());
        Assert.DoesNotContain("SUGGESTED_EVENT_VALUE", error.ToString());
        Assert.DoesNotContain("FINAL_EVENT_VALUE", error.ToString());
        Assert.DoesNotContain("synthetic-event", error.ToString());
        Assert.DoesNotContain("lineage/", error.ToString());
        Assert.Equal(new byte[] { 1, 2, 3 }, destination.ToArray());
    }

    [Fact]
    public async Task WriterPreservesExistingVersionNormalization()
    {
        var events = new[] { SyntheticEvent(1), SyntheticEvent(1), SyntheticEvent(1), SyntheticEvent(1) };
        events[0].Remove("schema_version");
        events[1]["schema_version"] = null;
        events[2]["schema_version"] = 0;
        events[3]["schema_version"] = 1.5;
        var store = new LineageStore();
        var restored = await store.ChangesFromParquetBytesAsync(await store.ChangesToParquetBytesAsync(events));
        Assert.All(restored, item => Assert.Equal(1L, item["schema_version"]!.GetValue<long>()));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public async Task WriterRejectsOtherUnsupportedNormalizedVersions(int version)
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() =>
            new LineageStore().ChangesToParquetBytesAsync([SyntheticEvent(version)]));
        Assert.Contains(version.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Message);
    }

    [Fact]
    public async Task WriterDoesNotExposeInvalidVersionText()
    {
        var item = SyntheticEvent(1);
        var path = string.Join('\\', "C:", "private", "VERY_SENSITIVE_EVENT_VALUE");
        item["schema_version"] = path;
        var error = await Assert.ThrowsAsync<FormatException>(() =>
            new LineageStore().ChangesToParquetBytesAsync([item]));
        Assert.DoesNotContain("VERY_SENSITIVE_EVENT_VALUE", error.ToString());
        Assert.DoesNotContain(path, error.ToString());
    }

    [Fact]
    public async Task ChangesReadPythonWrittenParquetWithNullableColumns()
    {
        var bytes = await WriteNullableChangesAsync();
        using (var input = new MemoryStream(bytes, writable: false))
        {
            await using var reader = await ParquetReader.CreateAsync(input);
            Assert.All(reader.Schema.DataFields, field => Assert.True(field.IsNullable));
        }

        var rows = await new LineageStore().ChangesFromParquetBytesAsync(bytes);

        Assert.Equal(2, rows.Count);
        Assert.Equal(1L, rows[0]["schema_version"]!.GetValue<long>());
        Assert.Equal(1L, rows[1]["schema_version"]!.GetValue<long>());
        Assert.Equal(1, rows[0]["previous_value"]!["before"]!.GetValue<int>());
        Assert.Equal(2, rows[0]["suggested_value"]!["amount"]!.GetValue<int>());
        Assert.Equal(3, rows[0]["final_value"]!["amount"]!.GetValue<int>());
        Assert.Equal("Sheet1", rows[0]["sheet_name"]!.GetValue<string>());
        Assert.Null(rows[1]["sheet_name"]);
        Assert.Null(rows[1]["member_row_id"]);
        Assert.Null(rows[1]["field_name"]);
        Assert.Null(rows[1]["decision"]);
        Assert.Null(rows[1]["suggestion_source"]);
        Assert.Null(rows[1]["rule_version"]);
        Assert.Null(rows[1]["model_version"]);
        Assert.Null(rows[1]["confidence"]);
        Assert.Equal("{}", rows[1]["metadata"]!.ToJsonString());
    }

    [Fact]
    public async Task ChangesRejectMissingColumns()
    {
        var missingField = new DataField<string>("event_id");
        var missingBytes = await WriteRawChangesAsync(new DataField[] { missingField });
        var missing = await Assert.ThrowsAsync<InvalidDataException>(
            () => new LineageStore().ChangesFromParquetBytesAsync(missingBytes));
        Assert.Equal(
            "Lineage change parquet is missing columns: schema_version, quote_dataset_id, source_dataset_id, sheet_name, member_row_id, field_name, operation, previous_value_json, suggested_value_json, final_value_json, decision, change_source, suggestion_source, rule_version, model_version, confidence, changed_at, metadata_json",
            missing.Message);

    }

    [Fact]
    public async Task ChangesRejectNonFiniteJsonNumbers()
    {
        var change = new JsonObject
        {
            ["previous_value"] = JsonValue.Create(double.NaN)
        };

        await Assert.ThrowsAsync<ArgumentException>(
            () => new LineageStore().ChangesToParquetBytesAsync([change]));
    }

    [Theory]
    [InlineData("future_event_field", "string")]
    [InlineData("future_numeric", "numeric")]
    [InlineData("future_nullable", "nullable")]
    [InlineData("future_binary", "binary")]
    [InlineData("Event_Id", "string")]
    [InlineData("future_business_field", "string")]
    public async Task ChangesRejectUnknownColumnsSafely(string column, string kind)
    {
        var store = new LineageStore();
        var source = await store.ChangesToParquetBytesAsync([SyntheticEvent(1)]);
        var bytes = await RewriteChangesAsync(source, column, kind);
        var exception = await Assert.ThrowsAsync<ArgumentException>(() => store.ChangesFromParquetBytesAsync(bytes));
        Assert.Equal($"lineage_store: unsupported change-event column '{column}'", exception.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_EVENT_VALUE", exception.ToString());
        Assert.DoesNotContain("ADJACENT_EVENT_VALUE", exception.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangesRejectFutureAndMixedEventVersions(bool mixed)
    {
        var store = new LineageStore();
        var bytes = mixed
            ? await WriteNullableChangesAsync(1, 99)
            : await RewriteChangesAsync(await store.ChangesToParquetBytesAsync([SyntheticEvent(1)]), version: 99);
        var error = await Assert.ThrowsAsync<ArgumentException>(() => store.ChangesFromParquetBytesAsync(bytes));
        Assert.Contains("99", error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_EVENT_VALUE", error.ToString());
        Assert.DoesNotContain("ADJACENT_EVENT_VALUE", error.ToString());
    }

    [Fact]
    public async Task ChangesRejectNullEventVersion()
    {
        var bytes = await WriteNullableChangesAsync(1, null);
        var error = await Assert.ThrowsAsync<ArgumentException>(
            () => new LineageStore().ChangesFromParquetBytesAsync(bytes));
        Assert.Contains("null", error.Message);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(2)]
    public async Task ChangesRejectOtherUnsupportedVersions(int version)
    {
        var store = new LineageStore();
        var source = await store.ChangesToParquetBytesAsync([SyntheticEvent(1)]);
        var bytes = await RewriteChangesAsync(source, version: version);
        var error = await Assert.ThrowsAsync<ArgumentException>(() => store.ChangesFromParquetBytesAsync(bytes));
        Assert.Contains(version.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Message);
        Assert.DoesNotContain("ADJACENT_EVENT_VALUE", error.Message);
    }

    [Fact]
    public async Task ChangesRedactUnsafeColumnNames()
    {
        var store = new LineageStore();
        var source = await store.ChangesToParquetBytesAsync([SyntheticEvent(1)]);
        foreach (var name in new[] { string.Join('\\', "C:", "private", "event"), "future\ncolumn" })
        {
            var bytes = await RewriteChangesAsync(source, name);
            var error = await Assert.ThrowsAsync<ArgumentException>(() => store.ChangesFromParquetBytesAsync(bytes));
            Assert.Equal("lineage_store: unsupported change-event column '<invalid column name>'", error.Message);
            Assert.DoesNotContain("VERY_SENSITIVE_EVENT_VALUE", error.Message);
        }
    }

    [Fact]
    public async Task UnknownColumnIsRejectedBeforeCorruptedEventPagesAreDecoded()
    {
        var store = new LineageStore();
        var source = await store.ChangesToParquetBytesAsync([SyntheticEvent(1)]);
        var bytes = await RewriteChangesAsync(source, "future_event_field");
        var footerLength = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 8, 4));
        Array.Clear(bytes, 4, bytes.Length - footerLength - 12);
        var error = await Assert.ThrowsAsync<ArgumentException>(() => store.ChangesFromParquetBytesAsync(bytes));
        Assert.Contains("future_event_field", error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_EVENT_VALUE", error.Message);
    }

    [Fact]
    public async Task ChangesAcceptEmptyAndReorderedSupportedSchemaAndPreserveJsonValues()
    {
        var store = new LineageStore();
        Assert.Empty(await store.ChangesFromParquetBytesAsync(await store.ChangesToParquetBytesAsync([])));
        var item = SyntheticEvent(1);
        item["previous_value"] = new JsonObject { ["arbitrary_key"] = "value" };
        item["suggested_value"] = new JsonObject { ["future_suggestion_key"] = 1 };
        item["final_value"] = new JsonObject { ["future_final_key"] = 2 };
        var source = await store.ChangesToParquetBytesAsync([item]);
        var reordered = await RewriteChangesAsync(source);
        var restored = Assert.Single(await store.ChangesFromParquetBytesAsync(reordered));
        Assert.Equal("value", restored["previous_value"]!["arbitrary_key"]!.GetValue<string>());
        Assert.Equal(1, restored["suggested_value"]!["future_suggestion_key"]!.GetValue<int>());
        Assert.Equal(2, restored["final_value"]!["future_final_key"]!.GetValue<int>());
        Assert.Equal("VERY_SENSITIVE_EVENT_VALUE", restored["metadata"]!["safe_key"]!.GetValue<string>());
    }

    [Fact]
    public async Task ChangesRejectWrongSchemaVersionColumnType()
    {
        var fields = RawChangeFields();
        fields[1] = new DataField<string>("schema_version");
        var bytes = await WriteRawChangesAsync(fields);
        await Assert.ThrowsAsync<ArgumentException>(() => new LineageStore().ChangesFromParquetBytesAsync(bytes));
    }

    private static JsonObject SyntheticEvent(int version) => new()
    {
        ["event_id"] = "synthetic-event",
        ["schema_version"] = version,
        ["quote_dataset_id"] = "synthetic-quote",
        ["source_dataset_id"] = "synthetic-source",
        ["operation"] = "cell_change",
        ["previous_value"] = "ADJACENT_EVENT_VALUE",
        ["metadata"] = new JsonObject { ["safe_key"] = "VERY_SENSITIVE_EVENT_VALUE" }
    };

    internal static async Task<byte[]> RewriteChangesAsync(
        byte[] source, string? unknownName = null, string kind = "string", long? version = null,
        bool injectMarker = false)
    {
        using var input = new MemoryStream(source);
        await using var reader = await ParquetReader.CreateAsync(input);
        var fields = reader.Schema.DataFields.Reverse().ToArray();
        DataField? unknown = unknownName is null ? null : kind switch
        {
            "numeric" => new DataField<long>(unknownName),
            "binary" => new DataField<byte[]>(unknownName),
            _ => new DataField<string>(unknownName, nullable: kind == "nullable")
        };
        var schema = unknown is null ? new ParquetSchema(fields) : new ParquetSchema([.. fields, unknown]);
        using var output = new MemoryStream();
        await using (var writer = await ParquetWriter.CreateAsync(schema, output))
        {
            for (var index = 0; index < reader.RowGroupCount; index++)
            {
                using var sourceGroup = reader.OpenRowGroupReader(index);
                using var targetGroup = writer.CreateRowGroup();
                var count = checked((int)sourceGroup.RowCount);
                foreach (var field in fields)
                {
                    if (injectMarker && field.Name == "metadata_json")
                        await targetGroup.WriteAsync(field, Enumerable.Repeat(
                            "{\"probe\":\"ADJACENT_EVENT_VALUE\",\"sensitive\":\"VERY_SENSITIVE_EVENT_VALUE\"}", count).ToArray());
                    else
                        await CopyChangeColumnAsync(sourceGroup, targetGroup, field, count, version);
                }
                if (unknown is not null)
                    await WriteUnknownEventColumnAsync(targetGroup, unknown, kind, count);
            }
        }

        return output.ToArray();
    }

    private static async Task CopyChangeColumnAsync(
        ParquetRowGroupReader source, ParquetRowGroupWriter target, DataField field, int count, long? version)
    {
        if (field.ClrType == typeof(long))
        {
            var values = new long?[count];
            await source.ReadAsync<long>(field, values.AsMemory());
            if (version.HasValue && field.Name == "schema_version")
                Array.Fill(values, version);
            await target.WriteAsync<long>(field, values.AsMemory());
        }
        else if (field.ClrType == typeof(double))
        {
            var values = new double?[count];
            await source.ReadAsync<double>(field, values.AsMemory());
            await target.WriteAsync<double>(field, values.AsMemory());
        }
        else
        {
            var values = new string?[count];
            await source.ReadAsync(field, values.AsMemory());
            await target.WriteAsync(field, values);
        }
    }

    private static async Task WriteUnknownEventColumnAsync(
        ParquetRowGroupWriter group, DataField field, string kind, int count)
    {
        if (kind == "numeric")
            await group.WriteAsync<long>(field, Enumerable.Repeat(42L, count).ToArray().AsMemory());
        else if (kind == "binary")
            await group.WriteAsync(field, Enumerable.Repeat(
                System.Text.Encoding.UTF8.GetBytes("VERY_SENSITIVE_EVENT_VALUE"), count).ToArray());
        else
            await group.WriteAsync(field, Enumerable.Repeat(
                kind == "nullable" ? null : "VERY_SENSITIVE_EVENT_VALUE", count).ToArray());
    }

    private static MemberRowRecord MemberRecord(string name, string memberId) => new(
        name, memberId, "F", "1980-01-02", 1234.5, "A", string.Empty,
        1000, null, null, null, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
        "row-1", 1, "csv_import", null, null, null, string.Empty, null);

    private static MemberRowRecord BlankMemberRecord() => new(
        string.Empty, string.Empty, string.Empty, string.Empty, null, string.Empty, string.Empty,
        null, null, null, null, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
        string.Empty, null, string.Empty, string.Empty, null, null, string.Empty, null);

    private static DataField[] NullableChangeFields() =>
    [
        new DataField<string>("event_id", nullable: true),
        new DataField<long>("schema_version", nullable: true),
        new DataField<string>("quote_dataset_id", nullable: true),
        new DataField<string>("source_dataset_id", nullable: true),
        new DataField<string>("sheet_name", nullable: true),
        new DataField<string>("member_row_id", nullable: true),
        new DataField<string>("field_name", nullable: true),
        new DataField<string>("operation", nullable: true),
        new DataField<string>("previous_value_json", nullable: true),
        new DataField<string>("suggested_value_json", nullable: true),
        new DataField<string>("final_value_json", nullable: true),
        new DataField<string>("decision", nullable: true),
        new DataField<string>("change_source", nullable: true),
        new DataField<string>("suggestion_source", nullable: true),
        new DataField<string>("rule_version", nullable: true),
        new DataField<string>("model_version", nullable: true),
        new DataField<double>("confidence", nullable: true),
        new DataField<string>("changed_at", nullable: true),
        new DataField<string>("metadata_json", nullable: true)
    ];

    private static async Task<byte[]> WriteNullableChangesAsync(long? firstVersion = 1, long? secondVersion = 1)
    {
        var fields = NullableChangeFields();
        using var output = new MemoryStream();
        await using (var writer = await ParquetWriter.CreateAsync(new ParquetSchema(fields), output))
        {
            using var group = writer.CreateRowGroup();
            await group.WriteAsync(fields[0], new string?[] { "e1", "e2" });
            await group.WriteAsync<long>(fields[1], new long?[] { firstVersion, secondVersion }.AsMemory());
            await group.WriteAsync(fields[2], new string?[] { "q1", "q2" });
            await group.WriteAsync(fields[3], new string?[] { "s1", "s2" });
            await group.WriteAsync(fields[4], new string?[] { "Sheet1", null });
            await group.WriteAsync(fields[5], new string?[] { "m1", null });
            await group.WriteAsync(fields[6], new string?[] { "salary", null });
            await group.WriteAsync(fields[7], new string?[] { "cell_change", "row_added" });
            await group.WriteAsync(fields[8], new string?[] { "{\"before\":1}", null });
            await group.WriteAsync(fields[9], new string?[] { "{\"amount\":2}", "null" });
            await group.WriteAsync(fields[10], new string?[] { "{\"amount\":3}", "null" });
            await group.WriteAsync(fields[11], new string?[] { "accepted", null });
            await group.WriteAsync(fields[12], new string?[] { "user", "import" });
            await group.WriteAsync(fields[13], new string?[] { "rule", null });
            await group.WriteAsync(fields[14], new string?[] { "r1", null });
            await group.WriteAsync(fields[15], new string?[] { "m1", null });
            await group.WriteAsync<double>(fields[16], new double?[] { 0.9, null }.AsMemory());
            await group.WriteAsync(fields[17], new string?[] { "2026-01-01", "2026-01-02" });
            await group.WriteAsync(fields[18], new string?[] { "{\"source\":\"python\"}", null });
        }

        return output.ToArray();
    }

    private static DataField[] RawChangeFields()
    {
        DataField[] fields =
        [
            new DataField<string>("event_id"),
            new DataField<long>("schema_version"),
            new DataField<string>("quote_dataset_id"),
            new DataField<string>("source_dataset_id"),
            new DataField<string>("sheet_name", nullable: true),
            new DataField<string>("member_row_id", nullable: true),
            new DataField<string>("field_name", nullable: true),
            new DataField<string>("operation"),
            new DataField<string>("previous_value_json"),
            new DataField<string>("suggested_value_json"),
            new DataField<string>("final_value_json"),
            new DataField<string>("decision", nullable: true),
            new DataField<string>("change_source"),
            new DataField<string>("suggestion_source", nullable: true),
            new DataField<string>("rule_version", nullable: true),
            new DataField<string>("model_version", nullable: true),
            new DataField<double>("confidence", nullable: true),
            new DataField<string>("changed_at"),
            new DataField<string>("metadata_json")
        ];
        return fields;
    }

    private static async Task<byte[]> WriteRawChangesAsync(DataField[] fields)
    {
        using var output = new MemoryStream();
        await using (var writer = await ParquetWriter.CreateAsync(new ParquetSchema(fields), output))
        {
            using var group = writer.CreateRowGroup();
            foreach (var field in fields)
            {
                if (field.Name == "schema_version" && field.ClrType == typeof(long))
                {
                    await group.WriteAsync<long>(field, new long[] { 1 }.AsMemory());
                }
                else if (field.Name == "confidence")
                {
                    await group.WriteAsync<double>(field, new double?[] { null }.AsMemory());
                }
                else
                {
                    var value = field.Name switch
                    {
                        "schema_version" => "not-a-number",
                        "event_id" => "e1",
                        "operation" => "cell_change",
                        "previous_value_json" or "suggested_value_json" or "final_value_json" => "null",
                        "metadata_json" => "{}",
                        _ => null
                    };
                    await group.WriteAsync(field, new[] { value! });
                }
            }
        }

        return output.ToArray();
    }
}
