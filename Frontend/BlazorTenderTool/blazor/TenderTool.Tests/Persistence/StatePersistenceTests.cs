#nullable enable

using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Parquet;
using Parquet.Schema;
using TenderTool.Application.Persistence;
using TenderTool.Application.Progress;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Schemes;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Infrastructure.Progress;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;
using TenderTool.Tests.Progress;
using TenderTool.Tests;

namespace TenderTool.Tests.Persistence;

public sealed class StatePersistenceTests
{
    [Fact]
    public void EmptyStateRoundTripsAsVersionedJson()
    {
        var persistence = new StatePersistence(CreateRegistry());
        var json = persistence.SaveStateJson(new AppState(CreateRegistry()));

        var restored = persistence.LoadStateJson(json);

        Assert.Contains("\"save_format_version\": 1", json);
        Assert.Single(restored.Quotes);
        Assert.Equal("Quote 1", restored.ActiveQuote.Name);
        Assert.Empty(restored.Categories.Items);
        Assert.Empty(restored.Summary);
    }

    [Fact]
    public void JsonRoundTripPreservesApplicationQuotesAndCategoryOrdering()
    {
        var persistence = new StatePersistence(CreateRegistry());
        var state = CreatePopulatedState();

        var json = persistence.SaveStateJson(state);
        var restored = persistence.LoadStateJson(json);

        Assert.Equal(1, restored.ActiveIndex);
        Assert.Equal(["First", "Café"], restored.Categories.Items.Select(item => item.Name));
        Assert.Equal([1003, 1001], restored.Categories.Items.Select(item => item.Id.Value));
        Assert.Equal(["Quote 1", "Renewal"], restored.Quotes.Select(quote => quote.Name));
        Assert.Equal("Résumé", restored.Summary["label"]!.GetValue<string>());
    }

    [Fact]
    public void JsonRoundTripPreservesSchemeSelectionPremiumRefundAndProductValues()
    {
        var persistence = new StatePersistence(CreateRegistry());
        var state = CreatePopulatedState();
        var json = persistence.SaveStateJson(state);

        var restored = persistence.LoadStateJson(json);
        var quote = restored.Quotes[0];
        var product = Assert.IsType<ProductRuleCategory>(
            quote.Benefit("GLA", new CategoryId(1003)));

        Assert.Equal(new DateOnly(2026, 3, 1), quote.Scheme.Details.EffectiveDateOfData);
        Assert.Equal(0.82m, quote.Scheme.Commission.PercentageApplied);
        Assert.Equal("custom", quote.Selection!.Variant("GLA"));
        Assert.True(quote.PremiumRefund.Enabled);
        Assert.True(quote.PremiumRefund.AppliesTo("GLA"));
        Assert.Equal("Legacy GLA", GetValue(product, "category_name").TextValue);
        Assert.Equal("text", GetValue(product, "text_field").TextValue);
        Assert.True(GetValue(product, "boolean_field").BooleanValue);
        Assert.Equal(23L, GetValue(product, "integer_field").IntegerValue);
        Assert.Equal(12.5m, GetValue(product, "number_field").NumberValue);
        Assert.True(product.TryGetFieldValue("empty_field", out var emptyValue));
        Assert.Null(emptyValue);
    }

    [Fact]
    public void JsonRoundTripPreservesBenefitVariantsMemberSheetsAndLineage()
    {
        var persistence = new StatePersistence(CreateRegistry());
        var state = CreatePopulatedState();
        var json = persistence.SaveStateJson(state);

        var restored = persistence.LoadStateJson(json);
        var quote = restored.Quotes[0];
        var gip = Assert.IsType<GipTipBenefit>(
            quote.Benefits.GetBenefitCell("GIP", new CategoryId(1003)));
        var extFc = Assert.IsType<ExtFcBenefit>(
            quote.Benefits.GetBenefitDetail("Extended Family Cover", new CategoryId(1001)));
        var orb = Assert.IsType<OrbProductDetail>(
            quote.Benefits.GetBenefitDetail("GLA", new CategoryId(1003)));
        var names = quote.Members.MemberSheetNames;
        var row = Assert.Single(quote.Members.GetSheetRows("Future Sheet"));

        Assert.Equal("Own Occupation", gip.Initial.DisabilityType);
        Assert.Equal(13500m, extFc.ParentBands[0].Cover);
        Assert.Equal("salary multiple", orb.BenefitStructure);
        Assert.Equal(["Member Data", "Future Sheet"], names);
        Assert.Equal("Synthetic Member", row.Name);
        Assert.Equal(62.5m, row.Nra);
        Assert.Empty(row.Computed);
        Assert.Equal("source-1", quote.Members.Lineage!.SourceDatasetId);
        Assert.Equal("cell_change", quote.Members.Lineage.Changes[0]["operation"]!.GetValue<string>());
        Assert.DoesNotContain("\"computed\"", json);
        Assert.DoesNotContain("GipTipBenefit", json);
        Assert.DoesNotContain("__dataclass__", json);
    }

    [Fact]
    public void LoadRejectsUnsupportedVersionsAndMalformedState()
    {
        var persistence = new StatePersistence(CreateRegistry());

        var versionError = Assert.Throws<InvalidDataException>(
            () => persistence.LoadStateJson("{\"save_format_version\":9,\"payload\":{}}"));
        var objectVersionError = Assert.Throws<InvalidDataException>(
            () => persistence.LoadStateJson(
                "{\"save_format_version\":{\"x\":1},\"payload\":{}}"));
        var shapeError = Assert.Throws<InvalidDataException>(
            () => persistence.LoadStateJson("{\"save_format_version\":1,\"payload\":{}}"));

        Assert.Equal(
            "state_persistence: save file format version 9 is not supported by this app version (expects 1).",
            versionError.Message);
        Assert.Equal(
            "state_persistence: save file format version {'x': 1} is not supported by this app version (expects 1).",
            objectVersionError.Message);
        Assert.Equal(
            "state_persistence: malformed dict in saved file: {}",
            shapeError.Message);
    }

    [Fact]
    public void ContainerProbeRecognizesOnlyZipMagicPrefix()
    {
        Assert.True(StatePersistence.IsContainer([0x50, 0x4B, 0x03, 0x04, 0x00]));
        Assert.False(StatePersistence.IsContainer([0x50, 0x4B, 0x03]));
        Assert.False(StatePersistence.IsContainer([0x00, 0x00, 0x00, 0x00]));
    }

    internal static byte[] ReadGoldenContainer()
    {
        return File.ReadAllBytes(Path.Combine(
            TestRepositoryRoot.Find(), TestRepositoryRoot.SharedGoldenFile));
    }

    private static byte[] ToVersion2(byte[] source)
    {
        using var input = new MemoryStream(source, writable: false);
        using var original = new ZipArchive(input, ZipArchiveMode.Read);
        using var output = new MemoryStream();
        using (var upgraded = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in original.Entries.Where(entry => entry.FullName != "lineage/index.json"))
            {
                using var entryStream = entry.Open();
                using var content = new MemoryStream();
                entryStream.CopyTo(content);
                var bytes = content.ToArray();
                if (entry.FullName == "state.json")
                {
                    var envelope = JsonNode.Parse(bytes)!.AsObject();
                    envelope["save_format_version"] = 2;
                    bytes = System.Text.Encoding.UTF8.GetBytes(envelope.ToJsonString());
                }

                using var target = upgraded.CreateEntry(entry.FullName).Open();
                target.Write(bytes);
            }
        }

        return output.ToArray();
    }

    [Fact]
    public async Task PythonV3GoldenContainerLoadsAndPreservesLegacyStateValues()
    {
        var persistence = new StatePersistence(CreateRegistry());
        var restored = await persistence.LoadStateBytesAsync(ReadGoldenContainer());

        Assert.Equal(["Category A", "Category B", "Other members"],
            restored.Categories.Items.Select(item => item.Name));
        Assert.Equal(["Quote 1", "Quote 2"], restored.Quotes.Select(quote => quote.Name));
        Assert.NotEmpty(restored.Quotes[0].Members.Lineage!.SourceDatasetId);
        Assert.NotEmpty(restored.Quotes[0].Members.GetSheetRows("Member Data"));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task UnknownMemberColumnContainerIsRejectedSafely(bool native, bool initial)
    {
        var persistence = new StatePersistence(CreateRegistry());
        var source = ReadGoldenContainer();
        if (native)
            source = await persistence.SaveStateBytesAsync(await persistence.LoadStateBytesAsync(source));

        var entry = initial ? InitialParquetEntry(source) : "members/q0_s0.parquet";
        var altered = await RewriteMemberColumnsAsync(ReadContainerEntry(source, entry), addUnknown: true);
        var bytes = RewriteGoldenContainerEntry(source, entry, altered);
        var exception = await Assert.ThrowsAsync<ArgumentException>(() => persistence.LoadStateBytesAsync(bytes));
        Assert.Equal("member_store: unsupported member column 'future_member_identifier'", exception.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_MEMBER_VALUE", exception.ToString());
        Assert.DoesNotContain("members/", exception.ToString());
        Assert.DoesNotContain("lineage/", exception.ToString());

        var codec = new ProgressFileCodec(persistence, new ProgressFileLimits
        {
            MaximumUploadBytes = 67108864,
            MaximumExpandedBytes = 268435456,
            MaximumParquetRows = 1000000
        });
        using var sourceStream = new MemoryStream(bytes);
        var wrapped = await Assert.ThrowsAsync<ProgressFileException>(() => codec.ReadAsync(sourceStream));
        Assert.Equal(exception.Message, Assert.IsType<ArgumentException>(wrapped.InnerException).Message);
        Assert.DoesNotContain("VERY_SENSITIVE_MEMBER_VALUE", wrapped.ToString());
        Assert.DoesNotContain("members/", wrapped.ToString());
        Assert.DoesNotContain("lineage/", wrapped.ToString());

        await using var database = await AutosaveTestDatabase.CreateAsync();
        var current = new AppState(CreateRegistry());
        var originalQuote = current.ActiveQuote;
        var repository = new ProgressFileTestRepository(database.CreateRepository());
        var session = new LocalAutosaveSession(current, repository);
        await session.SaveAsync();
        var before = session.Current;
        repository.BeforeSave = _ => throw new InvalidOperationException("Unexpected candidate save.");
        using var openStream = new MemoryStream(bytes);

        await Assert.ThrowsAsync<ProgressFileException>(() =>
            new ProgressFileService(current, codec, session).OpenAsync(openStream));
        Assert.Same(originalQuote, current.ActiveQuote);
        Assert.Equal(before, session.Current);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task MemberContainerAcceptsReorderedOrMissingKnownColumn(bool native, bool missing)
    {
        var persistence = new StatePersistence(CreateRegistry());
        var source = ReadGoldenContainer();
        if (native)
            source = await persistence.SaveStateBytesAsync(await persistence.LoadStateBytesAsync(source));

        const string entry = "members/q0_s0.parquet";
        var altered = await RewriteMemberColumnsAsync(ReadContainerEntry(source, entry), false, missing);
        var bytes = RewriteGoldenContainerEntry(source, entry, altered);
        var state = await persistence.LoadStateBytesAsync(bytes);
        var rows = state.Quotes[0].Members.GetSheetRows("Member Data");

        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.Null(row.Nra));
        var reloaded = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        Assert.Equal(rows.Count, reloaded.Quotes[0].Members.GetSheetRows("Member Data").Count);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task EventSchemaContainerIsRejectedSafely(bool native, bool futureVersion)
    {
        var persistence = new StatePersistence(CreateRegistry());
        var source = ReadGoldenContainer();
        if (native)
            source = await persistence.SaveStateBytesAsync(await persistence.LoadStateBytesAsync(source));

        const string entry = "lineage/changes/q0.parquet";
        var changed = await LineageStoreTests.RewriteChangesAsync(
            ReadContainerEntry(source, entry),
            futureVersion ? null : "future_event_field",
            version: futureVersion ? 99 : null,
            injectMarker: true);
        var bytes = RewriteGoldenContainerEntry(source, entry, changed);
        var exception = await Assert.ThrowsAsync<ArgumentException>(() => persistence.LoadStateBytesAsync(bytes));
        Assert.Contains(futureVersion ? "99" : "future_event_field", exception.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_EVENT_VALUE", exception.ToString());
        Assert.DoesNotContain("ADJACENT_EVENT_VALUE", exception.ToString());
        Assert.DoesNotContain("lineage/", exception.Message);

        var codec = new ProgressFileCodec(persistence, new ProgressFileLimits
        {
            MaximumUploadBytes = 67108864,
            MaximumExpandedBytes = 268435456,
            MaximumParquetRows = 1000000
        });
        using var input = new MemoryStream(bytes);
        var wrapped = await Assert.ThrowsAsync<ProgressFileException>(() => codec.ReadAsync(input));
        Assert.Equal(exception.Message, Assert.IsType<ArgumentException>(wrapped.InnerException).Message);
        Assert.DoesNotContain("ADJACENT_EVENT_VALUE", wrapped.ToString());
        Assert.DoesNotContain("VERY_SENSITIVE_EVENT_VALUE", wrapped.ToString());
        Assert.DoesNotContain("lineage/", wrapped.Message);

        await using var database = await AutosaveTestDatabase.CreateAsync();
        var current = new AppState(CreateRegistry());
        var original = current.ActiveQuote;
        var repository = new ProgressFileTestRepository(database.CreateRepository());
        var session = new LocalAutosaveSession(current, repository);
        await session.SaveAsync();
        var before = session.Current;
        repository.BeforeSave = _ => throw new InvalidOperationException("Unexpected candidate save.");
        using var open = new MemoryStream(bytes);
        await Assert.ThrowsAsync<ProgressFileException>(() => new ProgressFileService(current, codec, session).OpenAsync(open));
        Assert.Same(original, current.ActiveQuote);
        Assert.Equal(before, session.Current);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task LineageEntryFailuresDoNotExposeDataOrPaths(bool native, bool missingFile)
    {
        var persistence = new StatePersistence(CreateRegistry());
        var source = ReadGoldenContainer();
        if (native) source = await persistence.SaveStateBytesAsync(await persistence.LoadStateBytesAsync(source));
        var originalIndex = JsonNode.Parse(ReadContainerEntry(source, "lineage/index.json"))!;
        var initialHash = originalIndex["initial_datasets"]![0]!["initial_hash"]!.GetValue<string>();
        var finalHash = originalIndex["quote_lineage"]![0]!["final_snapshot"]!["member_book_hash"]!.GetValue<string>();
        var path = string.Join('\\', "C:", "private", "VERY_SENSITIVE_LINEAGE_VALUE");
        var broken = RewriteGoldenContainer(source, "lineage/index.json", index =>
        {
            var entry = index["quote_lineage"]![0]!.AsObject();
            entry["future_entry_metadata"] = "VERY_SENSITIVE_LINEAGE_VALUE";
            entry["path_marker"] = path;
            if (missingFile) entry["changes_file"] = path;
            else entry["change_count"] = entry["change_count"]!.GetValue<int>() + 1;
        });
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => persistence.LoadStateBytesAsync(broken));
        Assert.Contains("lineage entry", error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_LINEAGE_VALUE", error.ToString());
        Assert.DoesNotContain(path, error.ToString());
        Assert.DoesNotContain(initialHash, error.ToString());
        Assert.DoesNotContain(finalHash, error.ToString());
        Assert.DoesNotContain("lineage/initial/", error.ToString());
        Assert.DoesNotContain("lineage/changes/", error.ToString());
        Assert.Null(error.InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LineageUnknownMetadataRetainsExistingRoundTripPolicy(bool native)
    {
        var persistence = new StatePersistence(CreateRegistry());
        var source = ReadGoldenContainer();
        if (native) source = await persistence.SaveStateBytesAsync(await persistence.LoadStateBytesAsync(source));
        var changed = RewriteGoldenContainer(source, "lineage/index.json", index =>
        {
            index["future_index_metadata"] = "root";
            index["quote_lineage"]![0]!["future_entry_metadata"] = "quote";
            index["initial_datasets"]![0]!["future_initial_metadata"] = new JsonObject { ["key"] = "initial" };
        });
        var restored = await persistence.LoadStateBytesAsync(changed);
        var output = await persistence.SaveStateBytesAsync(restored);
        var result = JsonNode.Parse(ReadContainerEntry(output, "lineage/index.json"))!;
        Assert.Null(result["future_index_metadata"]);
        Assert.Null(result["quote_lineage"]![0]!["future_entry_metadata"]);
        Assert.Equal("initial", result["initial_datasets"]![0]!["future_initial_metadata"]!["key"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AllLineageEntriesAreValidatedBeforeAnyChangeFileIsRead(bool native)
    {
        var persistence = new StatePersistence(CreateRegistry());
        var source = ReadGoldenContainer();
        if (native) source = await persistence.SaveStateBytesAsync(await persistence.LoadStateBytesAsync(source));
        var broken = RewriteGoldenContainer(source, "lineage/index.json", index =>
        {
            var entries = index["quote_lineage"]!.AsArray();
            var later = entries[0]!.DeepClone().AsObject();
            later.Remove("changes_file");
            later["future_entry_metadata"] = "VERY_SENSITIVE_LINEAGE_VALUE";
            entries.Add(later);
        });
        broken = RewriteGoldenContainer(broken, omittedEntry: "lineage/changes/q0.parquet");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => persistence.LoadStateBytesAsync(broken));
        Assert.Contains("changes_file", error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_LINEAGE_VALUE", error.ToString());
        Assert.DoesNotContain("lineage/changes/", error.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DuplicateInitialFileIsRejectedWithoutExposingItsName(bool native)
    {
        var persistence = new StatePersistence(CreateRegistry());
        var source = ReadGoldenContainer();
        if (native) source = await persistence.SaveStateBytesAsync(await persistence.LoadStateBytesAsync(source));
        var path = string.Join('\\', "C:", "private", "VERY_SENSITIVE_LINEAGE_VALUE");
        var broken = RewriteGoldenContainer(source, "lineage/index.json", index =>
        {
            var entries = index["initial_datasets"]!.AsArray();
            entries[0]!["file"] = path;
            entries.Add(entries[0]!.DeepClone());
        });
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => persistence.LoadStateBytesAsync(broken));
        Assert.Contains("initial dataset", error.Message);
        Assert.Contains("file", error.Message);
        Assert.DoesNotContain(path, error.ToString());
        Assert.DoesNotContain("VERY_SENSITIVE_LINEAGE_VALUE", error.ToString());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task EventContainerStillRejectsUnknownOperationsAndDuplicateIds(bool native, bool duplicate)
    {
        var persistence = new StatePersistence(CreateRegistry());
        var source = ReadGoldenContainer();
        if (native)
            source = await persistence.SaveStateBytesAsync(await persistence.LoadStateBytesAsync(source));

        const string entry = "lineage/changes/q0.parquet";
        var store = new LineageStore();
        var changes = (await store.ChangesFromParquetBytesAsync(ReadContainerEntry(source, entry))).ToList();
        var first = Assert.Single(changes);
        if (duplicate)
        {
            changes.Add((JsonObject)first.DeepClone());
            source = RewriteGoldenContainer(source, "lineage/index.json",
                index => index["quote_lineage"]![0]!["change_count"] = 2);
        }
        else
        {
            first["operation"] = "future_operation";
        }

        var bytes = RewriteGoldenContainerEntry(source, entry, await store.ChangesToParquetBytesAsync(changes));
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => persistence.LoadStateBytesAsync(bytes));
        Assert.Contains("change-event integrity failed", error.Message);
    }

    private static string InitialParquetEntry(byte[] source)
    {
        var index = JsonNode.Parse(ReadContainerEntry(source, "lineage/index.json"))!;
        return index["initial_datasets"]![0]!["file"]!.GetValue<string>();
    }

    private static byte[] ReadContainerEntry(byte[] source, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(source), ZipArchiveMode.Read);
        using var entry = archive.GetEntry(name)!.Open();
        using var output = new MemoryStream();
        entry.CopyTo(output);
        return output.ToArray();
    }

    private static async Task<byte[]> RewriteMemberColumnsAsync(byte[] source, bool addUnknown, bool omitNra = false)
    {
        using var input = new MemoryStream(source);
        await using var reader = await ParquetReader.CreateAsync(input);
        var fields = reader.Schema.DataFields.Where(field => !omitNra || field.Name != "nra").Reverse().ToArray();
        var unknown = new DataField<string>("future_member_identifier");
        var schema = addUnknown ? new ParquetSchema([.. fields, unknown]) : new ParquetSchema(fields);
        using var output = new MemoryStream();
        await using (var writer = await ParquetWriter.CreateAsync(schema, output))
        {
            for (var index = 0; index < reader.RowGroupCount; index++)
            {
                using var sourceGroup = reader.OpenRowGroupReader(index);
                using var targetGroup = writer.CreateRowGroup();
                var count = checked((int)sourceGroup.RowCount);
                foreach (var field in fields)
                    await CopyMemberColumnAsync(sourceGroup, targetGroup, field, count);
                if (addUnknown)
                    await targetGroup.WriteAsync(unknown, Enumerable.Repeat("VERY_SENSITIVE_MEMBER_VALUE", count).ToArray());
            }
        }

        return output.ToArray();
    }

    private static async Task CopyMemberColumnAsync(
        ParquetRowGroupReader source, ParquetRowGroupWriter target, DataField field, int count)
    {
        if (field.ClrType == typeof(long))
        {
            var values = new long?[count];
            await source.ReadAsync<long>(field, values.AsMemory());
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

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(2, false, false)]
    [InlineData(3, false, false)]
    [InlineData(3, true, false)]
    [InlineData(3, true, true)]
    public async Task PythonUnknownProductFieldIsNotSilentlyLost(
        int version, bool malformedObject, bool invalidCategory)
    {
        const string marker = "VERY_SENSITIVE_SYNTHETIC_VALUE";
        var bytes = RewriteGoldenContainer(ReadGoldenContainer(), "state.json", envelope =>
        {
            var fields = PythonProductFields(envelope, "GLA");
            fields["category_name"] = "SYNTHETIC_SURROUNDING_PAYLOAD";
            fields["ch05_unknown_field"] = malformedObject
                ? new JsonObject { ["unexpected"] = marker }
                : JsonValue.Create(marker);
            if (invalidCategory)
            {
                PythonProductEntries(envelope)[0]![1]!["__dict__"]![0]![0] = "not-an-id";
            }
        });
        if (version == 2)
        {
            bytes = ToVersion2(bytes);
        }
        else if (version == 1)
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            using var reader = new StreamReader(archive.GetEntry("state.json")!.Open());
            var envelope = JsonNode.Parse(await reader.ReadToEndAsync())!.AsObject();
            envelope["save_format_version"] = 1;
            bytes = Encoding.UTF8.GetBytes(envelope.ToJsonString());
        }

        var persistence = await CreateRealPersistenceAsync();

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => persistence.LoadStateAnyAsync(bytes));

        Assert.Contains("GLA", exception.Message);
        Assert.Contains(invalidCategory ? "category ?." : "category 1000.", exception.Message);
        Assert.Contains("ch05_unknown_field", exception.Message);
        Assert.DoesNotContain(marker, exception.ToString());
        Assert.DoesNotContain("SYNTHETIC_SURROUNDING_PAYLOAD", exception.ToString());
    }

    [Fact]
    public async Task ProgressCodecRejectsUnknownPythonProductBeforeReturningCandidate()
    {
        var bytes = RewriteGoldenContainer(ReadGoldenContainer(), "state.json",
            envelope => PythonProductFields(envelope, "GLA")["future_field"] =
                "VERY_SENSITIVE_SYNTHETIC_VALUE");
        var codec = new ProgressFileCodec(new StatePersistence(CreateRegistry()), new ProgressFileLimits
        {
            MaximumUploadBytes = 67108864,
            MaximumExpandedBytes = 268435456,
            MaximumParquetRows = 1000000
        });
        using var stream = new MemoryStream(bytes);

        var exception = await Assert.ThrowsAsync<ProgressFileException>(() => codec.ReadAsync(stream));

        var detail = Assert.IsType<InvalidDataException>(exception.InnerException);
        Assert.Contains("future_field", detail.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_SYNTHETIC_VALUE", exception.ToString());
    }

    [Fact]
    public async Task NativeProductUnknownFieldBehaviorIsUnchanged()
    {
        var persistence = await CreateRealPersistenceAsync();
        var original = await persistence.LoadStateBytesAsync(ReadGoldenContainer());
        var document = JsonNode.Parse(persistence.SaveStateJson(original))!.AsObject();
        var category = document["payload"]!["quotes"]![0]!["product_categories"]!.AsArray()
            .First(item => item!["product_code"]!.GetValue<string>() == "GLA")!;
        category["fields"]!.AsArray().Add(new JsonObject
        {
            ["key"] = "ch05_unknown_field",
            ["kind"] = "text",
            ["text_value"] = "synthetic"
        });

        var restored = persistence.LoadStateJson(document.ToJsonString());

        Assert.IsType<GlaCategory>(restored.Quotes[0].Benefit("GLA", new CategoryId(1000)));
        Assert.DoesNotContain("ch05_unknown_field", persistence.SaveStateJson(restored));
    }

    [Fact]
    public async Task PythonFieldFromAnotherProductIsNotAcceptedForGla()
    {
        var bytes = RewriteGoldenContainer(ReadGoldenContainer(), "state.json",
            envelope => PythonProductFields(envelope, "GLA")["use_sp_member_data"] = true);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Contains("use_sp_member_data", exception.Message);
        Assert.Contains("GLA", exception.Message);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task LegacyPythonGlaWaiverIsIgnoredWithoutDiscardingOtherFields(int version)
    {
        var bytes = RewriteGoldenContainer(ReadGoldenContainer(), "state.json", envelope =>
        {
            var gla = PythonProductFields(envelope, "GLA");
            gla["include_waiver"] = true;
            gla["benefit_multiple"] = 1.256m;
        });
        if (version == 2)
        {
            bytes = ToVersion2(bytes);
        }
        else if (version == 1)
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            using var reader = new StreamReader(archive.GetEntry("state.json")!.Open());
            var envelope = JsonNode.Parse(await reader.ReadToEndAsync())!.AsObject();
            envelope["save_format_version"] = 1;
            bytes = Encoding.UTF8.GetBytes(envelope.ToJsonString());
        }
        var persistence = await CreateRealPersistenceAsync();
        var restored = await persistence.LoadStateAnyAsync(bytes);
        var gla = Assert.IsType<GlaCategory>(restored.Quotes[0].Benefit("GLA", new CategoryId(1000)));

        Assert.Equal(1.256m, gla.BenefitMultiple);
        Assert.False(gla.HasField("include_waiver"));
        Assert.DoesNotContain("include_waiver", persistence.SaveStateJson(restored));
    }

    [Fact]
    public async Task PythonProductKnownFieldsNullAndStructuralVariantRemainSupported()
    {
        var bytes = RewriteGoldenContainer(ReadGoldenContainer(), "state.json", envelope =>
        {
            var gla = PythonProductFields(envelope, "GLA");
            gla["category_name"] = "Synthetic GLA";
            gla["benefit_multiple"] = 2.5m;
            gla["nra"] = null;
            PythonProductFields(envelope, "LSDB")["variant"] = "Standalone";
        });

        var restored = await (await CreateRealPersistenceAsync()).LoadStateBytesAsync(bytes);
        var gla = Assert.IsType<GlaCategory>(restored.Quotes[0].Benefit("GLA", new CategoryId(1000)));
        var lsdb = Assert.IsType<LsdbCategory>(restored.Quotes[0].Benefit("LSDB", new CategoryId(1000)));
        Assert.Equal("Synthetic GLA", gla.CategoryName);
        Assert.Equal(2.5m, gla.BenefitMultiple);
        Assert.Null(gla.Nra);
        Assert.Equal("Standalone", lsdb.Variant);
    }

    [Fact]
    public async Task PythonProductEmptyFieldMapRemainsSupported()
    {
        var bytes = RewriteGoldenContainer(ReadGoldenContainer(), "state.json",
            envelope => PythonProductFields(envelope, "GLA").Clear());

        var restored = await (await CreateRealPersistenceAsync()).LoadStateBytesAsync(bytes);

        Assert.IsType<GlaCategory>(restored.Quotes[0].Benefit("GLA", new CategoryId(1000)));
    }

    [Fact]
    public async Task PythonUnknownProductCodeKeepsExistingFailure()
    {
        var bytes = RewriteGoldenContainer(ReadGoldenContainer(), "state.json", envelope =>
        {
            var products = PythonProductEntries(envelope);
            products[0]![0] = "Unknown Product";
        });

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Contains("unknown class 'GLACategory'", exception.Message);
    }

    [Fact]
    public async Task PythonUnknownOrbDetailFieldIsRejected()
    {
        var bytes = RewriteGoldenContainer(PythonGoldenWithOrbDetail("[35.0]"), "state.json", envelope =>
        {
            var details = envelope["payload"]!["fields"]!["quotes"]![0]!
                ["fields"]!["benefit_details"]!["__dict__"]!.AsArray();
            var orb = details.Single(item => item![0]!.GetValue<string>() == "GLA")!;
            orb[1]!["__dict__"]![0]![1]!["fields"]!["future_orb_field"] =
                "VERY_SENSITIVE_SYNTHETIC_VALUE";
        });

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Contains("future_orb_field", exception.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_SYNTHETIC_VALUE", exception.ToString());
    }

    [Theory]
    [InlineData("state", "SchemeState")]
    [InlineData("scheme", "SchemeInputs")]
    [InlineData("quote", "Quote")]
    [InlineData("refund", "PremiumRefund")]
    [InlineData("orb", "OrbProductDetail")]
    [InlineData("gip", "GIPTIPBenefit")]
    [InlineData("extfc", "ExtFCBenefit")]
    [InlineData("orb_band", "OrbAgeBand")]
    [InlineData("gip_period", "PeriodDef")]
    [InlineData("gip_layer", "BenefitLayer")]
    [InlineData("ext_band", "AgeBand")]
    public async Task PythonUnknownScopeFieldsRejectSafely(string scope, string className)
    {
        var persistence = await CreateRealPersistenceAsync();
        var bytes = PythonGoldenWithUnknownScopeField(scope, false);
        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => persistence.LoadStateBytesAsync(bytes));

        Assert.Contains("future_business_field", error.Message);
        Assert.Contains(className, error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_UNKNOWN_VALUE", error.ToString());
        Assert.DoesNotContain("SYNTHETIC_KNOWN_SCHEME_VALUE", error.ToString());
    }

    [Theory]
    [InlineData("state")]
    [InlineData("scheme")]
    [InlineData("quote")]
    [InlineData("refund")]
    [InlineData("orb")]
    [InlineData("gip")]
    [InlineData("extfc")]
    [InlineData("orb_band")]
    [InlineData("gip_period")]
    [InlineData("gip_layer")]
    [InlineData("ext_band")]
    public async Task PythonMalformedUnknownScopeFieldRejectsBeforeDecoding(string scope)
    {
        var bytes = PythonGoldenWithUnknownScopeField(scope, true);
        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Contains("future_business_field", error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_UNKNOWN_VALUE", error.ToString());
        Assert.DoesNotContain("SYNTHETIC_KNOWN_SCHEME_VALUE", error.ToString());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task PythonUnknownSchemeFieldIsRejectedAcrossVersions(int version)
    {
        var bytes = PythonGoldenWithUnknownScopeField("scheme", true);
        if (version == 2)
        {
            bytes = ToVersion2(bytes);
        }
        else if (version == 1)
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            using var reader = new StreamReader(archive.GetEntry("state.json")!.Open());
            var envelope = JsonNode.Parse(await reader.ReadToEndAsync())!.AsObject();
            envelope["save_format_version"] = 1;
            bytes = Encoding.UTF8.GetBytes(envelope.ToJsonString());
        }

        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateAnyAsync(bytes));

        Assert.Contains("SchemeInputs", error.Message);
        Assert.Contains("future_business_field", error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_UNKNOWN_VALUE", error.ToString());
    }

    [Theory]
    [InlineData("scheme", "tender_id")]
    [InlineData("quote", "chorus_quote_id")]
    public async Task PythonFutureIdentifiersAreNotSilentlyAccepted(string scope, string field)
    {
        var bytes = RewriteGoldenContainer(PythonGoldenWithRepresentativeDetails(), "state.json", envelope =>
        {
            var quote = envelope["payload"]!["fields"]!["quotes"]![0]!["fields"]!.AsObject();
            var target = scope == "scheme" ? quote["scheme"]!["fields"]!.AsObject() : quote;
            target[field] = "VERY_SENSITIVE_UNKNOWN_VALUE";
        });

        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Contains(field, error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_UNKNOWN_VALUE", error.ToString());
    }

    [Fact]
    public async Task PythonKnownDetailsAndNullFieldsRemainSupported()
    {
        var persistence = await CreateRealPersistenceAsync();
        var bytes = RewriteGoldenContainer(PythonGoldenWithRepresentativeDetails(), "state.json", envelope =>
        {
            var quote = envelope["payload"]!["fields"]!["quotes"]![0]!["fields"]!.AsObject();
            quote["scheme"]!["fields"]!["calc_date"] = null;
            quote["premium_refund"]!["fields"]!["pro_loading"] = null;
            quote["premium_refund"]!["fields"]!.AsObject().Remove("share_pct");
        });

        var state = await persistence.LoadStateBytesAsync(bytes);
        var quote = state.Quotes[0];
        var orb = Assert.IsType<OrbProductDetail>(
            quote.Benefits.GetBenefitDetail("GLA", new CategoryId(1000)));
        var gip = Assert.IsType<GipTipBenefit>(
            quote.Benefits.GetBenefitDetail("GIP", new CategoryId(1000)));
        var tip = Assert.IsType<GipTipBenefit>(
            quote.Benefits.GetBenefitDetail("TIP", new CategoryId(1000)));
        var extfc = Assert.IsType<ExtFcBenefit>(
            quote.Benefits.GetBenefitDetail("Extended Family Cover", new CategoryId(1000)));

        Assert.Equal("SYNTHETIC_KNOWN_SCHEME_VALUE", quote.Scheme.Details.SchemeName);
        Assert.Null(quote.Scheme.Details.CalculationDate);
        Assert.Null(quote.PremiumRefund.ProLoading);
        Assert.Null(quote.PremiumRefund.SharePct);
        Assert.Equal(35m, Assert.Single(orb.AgeBands).StartAge);
        Assert.Equal(0.65m, Assert.Single(gip.Initial.Layers).Pct);
        Assert.Equal(0.55m, Assert.Single(tip.Initial.Layers).Pct);
        Assert.Equal(12345m, Assert.Single(extfc.ParentBands).Cover);
        Assert.IsType<GlaCategory>(quote.Benefit("GLA", new CategoryId(1000)));
    }

    [Fact]
    public async Task ProgressCodecRejectsUnknownSchemeBeforeReturningCandidate()
    {
        var codec = new ProgressFileCodec(new StatePersistence(CreateRegistry()), new ProgressFileLimits
        {
            MaximumUploadBytes = 67108864,
            MaximumExpandedBytes = 268435456,
            MaximumParquetRows = 1000000
        });
        using var stream = new MemoryStream(PythonGoldenWithUnknownScopeField("scheme", true));

        var error = await Assert.ThrowsAsync<ProgressFileException>(() => codec.ReadAsync(stream));

        Assert.Contains("future_business_field", Assert.IsType<InvalidDataException>(error.InnerException).Message);
        Assert.DoesNotContain("VERY_SENSITIVE_UNKNOWN_VALUE", error.ToString());
    }

    [Fact]
    public async Task PythonUnknownAllocationCodeAndLineageMetadataRemainOutsideThisPolicy()
    {
        var bytes = RewriteGoldenContainer(ReadGoldenContainer(), "state.json", envelope =>
        {
            var quote = envelope["payload"]!["fields"]!["quotes"]![0]!["fields"]!.AsObject();
            quote["allocation"]!["__dict__"]!.AsArray().Add(new JsonArray(
                "Synthetic unknown product",
                new JsonObject { ["__set__"] = new JsonArray(1000) }));
            quote["member_lineage"]!["__dict__"]!.AsArray().Add(new JsonArray(
                "future_lineage_field", "synthetic metadata"));
        });

        var restored = await new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes);

        Assert.True(restored.Quotes[0].CategoryState.IsAllocated(
            "Synthetic unknown product", new CategoryId(1000)));
    }

    private static byte[] PythonGoldenWithRepresentativeDetails() =>
        RewriteGoldenContainer(PythonGoldenWithOrbDetail("[35.0]"), "state.json", envelope =>
        {
            var state = envelope["payload"]!["fields"]!.AsObject();
            var quote = state["quotes"]![0]!["fields"]!.AsObject();
            quote["scheme"]!["fields"]!["scheme_name"] = "SYNTHETIC_KNOWN_SCHEME_VALUE";
            var details = quote["benefit_details"]!["__dict__"]!.AsArray();
            details.Add(JsonNode.Parse("""
                ["Extended Family Cover",{"__dict__":[[1000,{"__dataclass__":"ExtFCBenefit","fields":{
                  "category_name":"Synthetic benefit",
                  "parent_bands":[{"__dataclass__":"AgeBand","fields":{"start_age":30,"end_age":64,"cover":12345}}]
                }}]]}]
                """));
        });

    private static byte[] PythonGoldenWithUnknownScopeField(string scope, bool malformed) =>
        RewriteGoldenContainer(PythonGoldenWithRepresentativeDetails(), "state.json", envelope =>
        {
            var state = envelope["payload"]!["fields"]!.AsObject();
            var quote = state["quotes"]![0]!["fields"]!.AsObject();
            var details = quote["benefit_details"]!["__dict__"]!.AsArray();
            JsonObject Detail(string code) =>
                details.Single(item => item![0]!.GetValue<string>() == code)!
                    [1]!["__dict__"]![0]![1]!["fields"]!.AsObject();
            var target = scope switch
            {
                "state" => state,
                "scheme" => quote["scheme"]!["fields"]!.AsObject(),
                "quote" => quote,
                "refund" => quote["premium_refund"]!["fields"]!.AsObject(),
                "orb" => Detail("GLA"),
                "gip" => Detail("GIP"),
                "extfc" => Detail("Extended Family Cover"),
                "orb_band" => Detail("GLA")["age_bands"]![0]!["fields"]!.AsObject(),
                "gip_period" => Detail("GIP")["initial"]!["fields"]!.AsObject(),
                "gip_layer" => Detail("GIP")["initial"]!["fields"]!["layers"]![0]!["fields"]!.AsObject(),
                "ext_band" => Detail("Extended Family Cover")["parent_bands"]![0]!["fields"]!.AsObject(),
                _ => throw new ArgumentOutOfRangeException(nameof(scope))
            };
            target["future_business_field"] = malformed
                ? new JsonObject { ["unexpected"] = "VERY_SENSITIVE_UNKNOWN_VALUE" }
                : JsonValue.Create("VERY_SENSITIVE_UNKNOWN_VALUE");
        });

    private static async Task<StatePersistence> CreateRealPersistenceAsync()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection().AddLocalProducts(references).BuildServiceProvider();
        return new StatePersistence(provider.GetRequiredService<ProductRegistry>());
    }

    private static JsonArray PythonProductEntries(JsonObject envelope) =>
        envelope["payload"]!["fields"]!["quotes"]![0]!
            ["fields"]!["benefits"]!["__dict__"]!.AsArray();

    private static JsonObject PythonProductFields(JsonObject envelope, string productCode)
    {
        var product = PythonProductEntries(envelope)
            .Single(entry => entry![0]!.GetValue<string>() == productCode)!;
        return product[1]!["__dict__"]![0]![1]!["fields"]!.AsObject();
    }

    [Fact]
    public async Task LoadStateAnyLoadsPythonV3GoldenContainer()
    {
        var persistence = new StatePersistence(CreateRegistry());

        var restored = await persistence.LoadStateAnyAsync(ReadGoldenContainer());

        Assert.Equal(["Quote 1", "Quote 2"], restored.Quotes.Select(quote => quote.Name));
        Assert.NotEmpty(restored.ActiveQuote.Members.GetSheetRows("Member Data"));
        Assert.NotEmpty(restored.ActiveQuote.Members.Lineage!.SourceDatasetId);
    }

    public static IEnumerable<object?[]> PythonOrbAgeBandCases =>
    [
        ["[35.0,55.0]", new decimal?[] { 35m, 55m }],
        ["[55.0,35.0]", new decimal?[] { 55m, 35m }],
        ["[42.0]", new decimal?[] { 42m }],
        ["[35.5,null,35.5]", new decimal?[] { 35.5m, null, 35.5m }],
        ["[]", Array.Empty<decimal?>()],
        [null, Array.Empty<decimal?>()],
        ["null", Array.Empty<decimal?>()]
    ];

    [Theory]
    [MemberData(nameof(PythonOrbAgeBandCases))]
    public async Task PythonV3OrbAgeBandsPreserveValuesAndOrder(
        string? agesJson, decimal?[] expected)
    {
        var bytes = PythonGoldenWithOrbDetail(agesJson);
        var restored = await new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes);
        var quote = restored.Quotes[0];
        var orb = Assert.IsType<OrbProductDetail>(
            quote.Benefits.GetBenefitDetail("GLA", new CategoryId(1000)));
        var gip = Assert.IsType<GipTipBenefit>(
            quote.Benefits.GetBenefitDetail("GIP", new CategoryId(1000)));
        var tip = Assert.IsType<GipTipBenefit>(
            quote.Benefits.GetBenefitDetail("TIP", new CategoryId(1000)));

        Assert.Equal(expected, orb.AgeBands.Select(band => band.StartAge));
        Assert.Equal("Synthetic ORB", orb.BenefitStructure);
        var flex = Assert.Single(orb.FlexCategories);
        Assert.Equal("A", flex.Label);
        Assert.Equal(1.5m, flex.Multiple);
        Assert.Equal(0.65m, Assert.Single(gip.Initial.Layers).Pct);
        Assert.Equal(12345m, gip.Initial.Layers[0].Threshold);
        Assert.Equal(0.55m, Assert.Single(tip.Initial.Layers).Pct);
    }

    private static byte[] PythonGoldenWithOrbDetail(string? agesJson) =>
        RewriteGoldenContainer(ReadGoldenContainer(), "state.json", envelope =>
        {
            var detail = JsonNode.Parse("""
                {"__dataclass__":"OrbProductDetail","fields":{
                  "benefit_structure":"Synthetic ORB",
                  "flex_categories":[{"__dataclass__":"OrbFlexCategory",
                                      "fields":{"label":"A","multiple":1.5}}]
                }}
                """)!.AsObject();
            if (agesJson is not null)
            {
                var ages = JsonNode.Parse(agesJson);
                detail["fields"]!["age_bands"] = ages is null ? null : new JsonArray(
                    ages.AsArray().Select(age => (JsonNode?)new JsonObject
                    {
                        ["__dataclass__"] = "OrbAgeBand",
                        ["fields"] = new JsonObject { ["start_age"] = age?.DeepClone() }
                    }).ToArray());
            }

            var details = envelope["payload"]!["fields"]!["quotes"]![0]!
                ["fields"]!["benefit_details"]!["__dict__"]!.AsArray();
            details.Add(new JsonArray("GLA", new JsonObject
            {
                ["__dict__"] = new JsonArray(new JsonArray(1000, detail))
            }));
            details.Add(JsonNode.Parse("""
                ["GIP",{"__dict__":[[1000,{"__dataclass__":"GIPTIPBenefit","fields":{
                  "initial":{"__dataclass__":"PeriodDef","fields":{
                    "layers":[{"__dataclass__":"BenefitLayer",
                               "fields":{"pct":0.65,"threshold":12345.0}}]
                  }}
                }}]]}]
                """));
            details.Add(JsonNode.Parse("""
                ["TIP",{"__dict__":[[1000,{"__dataclass__":"GIPTIPBenefit","fields":{
                  "initial":{"__dataclass__":"PeriodDef","fields":{
                    "layers":[{"__dataclass__":"BenefitLayer","fields":{"pct":0.55}}]
                  }}
                }}]]}]
                """));
        });

    [Fact]
    public async Task LoadStateAnyLoadsLegacyPythonJson()
    {
        const string legacyJson = """
            {
              "save_format_version": 1,
              "payload": {
                "__dataclass__": "SchemeState",
                "fields": {
                  "categories": {
                    "__dataclass__": "CategorySet",
                    "fields": { "items": [] }
                  },
                  "quotes": [{
                    "__dataclass__": "Quote",
                    "fields": {
                      "name": "Legacy JSON Quote",
                      "scheme": {
                        "__dataclass__": "SchemeInputs",
                        "fields": {
                          "quote_type": "New Business",
                          "quote_group": "",
                          "quote_number": 1,
                          "doer": "",
                          "checker": "",
                          "scheme_name": "",
                          "effective_date_of_data": null,
                          "calc_date": null,
                          "commencement": null,
                          "intermediary": "Broker",
                          "broker": "",
                          "client_manager": "",
                          "branch": "",
                          "alexander_forbes_scheme": false,
                          "commission_scale_country": "South Africa",
                          "pct_commission_applied": 1.0,
                          "initial_commission": false,
                          "collection_commission": false,
                          "collection_fee_pct_api": null,
                          "include_vat_on_commission": false,
                          "namibian_stamp_duty": false,
                          "premium_frequency": "Monthly",
                          "fee_structure": "Standard",
                          "gla_annual_rand_fee": null,
                          "gla_admin_fee_pct_api": null,
                          "industry": "",
                          "secondary_industry": "",
                          "country": "",
                          "salary_definition": "Pensionable",
                          "pear_tgp_pct": null
                        }
                      },
                      "allocation": { "__dict__": [] },
                      "locked": { "__dict__": [] },
                      "scheme_codes": { "__dict__": [] },
                      "pref_variant": { "__dict__": [] },
                      "selection": null,
                      "benefits": { "__dict__": [] },
                      "premium_refund": {
                        "__dataclass__": "PremiumRefund",
                        "fields": {
                          "enabled": false,
                          "period": 3,
                          "premium_definition": "Gross Premium",
                          "share_pct": 0.5,
                          "pct_of_premium": 0.85,
                          "losses_carried_forward": "Yes",
                          "pro_loading": 0.03,
                          "applies": { "__dict__": [] }
                        }
                      },
                      "benefit_details": { "__dict__": [] },
                      "members": { "__dict__": [] }
                    }
                  }],
                  "active": 0,
                  "summary": { "__dict__": [] }
                }
              }
            }
            """;
        var persistence = new StatePersistence(CreateRegistry());

        var restored = await persistence.LoadStateAnyAsync(Encoding.UTF8.GetBytes(legacyJson));

        Assert.Equal("Legacy JSON Quote", restored.ActiveQuote.Name);
    }

    [Fact]
    public async Task LoadStateAnyKeepsTypedJsonAndRejectsInvalidUtf8()
    {
        var persistence = new StatePersistence(CreateRegistry());
        var json = persistence.SaveStateJson(new AppState(CreateRegistry()));

        var restored = await persistence.LoadStateAnyAsync(Encoding.UTF8.GetBytes(json));
        var exception = await Assert.ThrowsAsync<DecoderFallbackException>(
            () => persistence.LoadStateAnyAsync([0xff]));

        Assert.Single(restored.Quotes);
        Assert.Equal(
            "'utf-8' codec can't decode byte 0xff in position 0: invalid start byte",
            exception.Message);
    }

    [Fact]
    public async Task LoadStateAnyPropagatesContainerCancellation()
    {
        var persistence = new StatePersistence(CreateRegistry());
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => persistence.LoadStateAnyAsync(
                ReadGoldenContainer(), cancellationSource.Token));
    }

    [Fact]
    public async Task PythonV2GoldenContainerCreatesLegacyBaselineWithoutLineageHistory()
    {
        var persistence = new StatePersistence(CreateRegistry());
        var restored = await persistence.LoadStateBytesAsync(ToVersion2(ReadGoldenContainer()));

        Assert.All(restored.Quotes, quote =>
        {
            Assert.Equal("legacy_baseline", quote.Members.Lineage!.LineageStatus);
            Assert.Empty(quote.Members.Lineage.Changes);
        });
        Assert.All(restored.Quotes.SelectMany(quote =>
            quote.Members.GetSheetRows("Member Data").Where(row => !row.IsBlank())),
            row => Assert.NotEmpty(row.MemberRowId));
    }

    [Fact]
    public async Task NativeContainerStoresMemberSheetsBeforeQuoteLineageEntries()
    {
        var state = new AppState(CreateRegistry());
        var quote = state.ActiveQuote;
        quote.Members.SetSheetRows("Member Data",
            [new MemberRow { Name = "Synthetic", MemberId = "SYN-1" }]);
        quote.Members.SetSheetRows("Future Sheet", []);

        var persistence = new StatePersistence(CreateRegistry());
        var bytes = await persistence.SaveStateBytesAsync(state);
        using var input = new MemoryStream(bytes);
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        var names = archive.Entries.Select(entry => entry.FullName).ToArray();

        Assert.Equal(
            ["state.json", "lineage/index.json", "members/q0_s0.parquet",
                "members/q0_s1.parquet", "lineage/changes/q0.parquet"],
            names);
        var restored = await persistence.LoadStateBytesAsync(bytes);
        Assert.Equal("Synthetic", Assert.Single(
            restored.ActiveQuote.Members.GetSheetRows("Member Data")).Name);
    }

    [Fact]
    public async Task PythonLegacyNestedUnknownDataclassIsRejected()
    {
        const string className = "FutureLineagePayload";
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            "state.json",
            envelope =>
            {
                var schemeState = envelope["payload"]!.AsObject();
                var quotes = schemeState["fields"]!["quotes"]!.AsArray();
                var quote = quotes[0]!.AsObject();
                var lineage = quote["fields"]!["member_lineage"]!.AsObject();
                var pairs = lineage["__dict__"]!.AsArray();
                pairs.Add(new JsonArray
                {
                    "future_extension",
                    new JsonObject
                    {
                        ["__dataclass__"] = className,
                        ["fields"] = new JsonObject()
                    }
                });
            });

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: unknown class 'FutureLineagePayload' "
            + "in saved file - this file may be from a newer/different "
            + "app version. Cannot reconstruct.",
            exception.Message);
    }

    [Fact]
    public async Task PythonV2NegativeMemberQuoteIndexTargetsLastQuote()
    {
        const string movedSheet = "Negative Index Sheet";
        var persistence = new StatePersistence(CreateRegistry());
        var v2 = ToVersion2(ReadGoldenContainer());
        var original = await persistence.LoadStateBytesAsync(v2);

        Assert.Equal(2, original.Quotes.Count);
        var expectedRows = original.Quotes[0].Members
            .GetSheetRows("Member Data")
            .Select(row => row.Name)
            .ToArray();
        Assert.NotEmpty(expectedRows);

        var bytes = RewriteGoldenContainer(
            v2,
            "state.json",
            envelope => MoveMemberSheetToLastQuote(envelope, movedSheet));

        var restored = await persistence.LoadStateBytesAsync(bytes);

        Assert.Equal(2, restored.Quotes.Count);
        Assert.Empty(
            restored.Quotes[0].Members.GetSheetRows(movedSheet));
        Assert.Equal(
            expectedRows,
            restored.Quotes[^1].Members
                .GetSheetRows(movedSheet)
                .Select(row => row.Name)
                .ToArray());
    }

    private static void MoveMemberSheetToLastQuote(JsonObject envelope, string movedSheet)
    {
        var first = envelope["members"]!.AsArray()
            .OfType<JsonObject>()
            .First(item =>
                item["quote"]!.GetValue<int>() == 0
                && item["sheet"]!.GetValue<string>() == "Member Data");
        first["quote"] = -1;
        first["sheet"] = movedSheet;
    }

    [Fact]
    public async Task LineageIndexRequiresStructureButAcceptsUnknownMetadata()
    {
        var persistence = new StatePersistence(CreateRegistry());
        var python = ReadGoldenContainer();
        var native = await persistence.SaveStateBytesAsync(await persistence.LoadStateBytesAsync(python));
        string[] cases =
        [
            "missing_quote_lineage", "null_quote_lineage", "wrong_quote_lineage",
            "missing_initial_datasets", "null_initial_datasets", "wrong_initial_datasets",
            "missing_schema_version", "null_schema_version", "future_schema_version", "wrong_schema_version",
            "empty_quote_lineage", "empty_initial_datasets", "initial_missing_file",
            "initial_null_file", "initial_wrong_file", "initial_missing_hash", "initial_null_hash", "initial_wrong_hash",
            "unreferenced_initial_missing_hash",
            "quote_missing_changes_file", "quote_null_changes_file", "quote_missing_index", "quote_null_index",
            "quote_wrong_index_type", "missing_change_count", "unknown_metadata"
        ];
        var failures = new List<string>();
        foreach (var (dialect, source) in new[] { ("python", python), ("native", native) })
        {
            foreach (var scenario in cases)
            {
                var bytes = RewriteGoldenContainer(source, "lineage/index.json",
                    index => MutateLineageIndex(index, scenario));
                var error = await Record.ExceptionAsync(() => persistence.LoadStateBytesAsync(bytes));
                if (scenario is "empty_quote_lineage" or "empty_initial_datasets" or "unknown_metadata"
                    or "missing_change_count" or "unreferenced_initial_missing_hash")
                {
                    if (error is not null) failures.Add($"{dialect}:{scenario}={error.GetType().Name}");
                    continue;
                }

                var field = scenario.Contains("schema_version", StringComparison.Ordinal) ? "schema_version"
                    : scenario.Contains("quote_lineage", StringComparison.Ordinal) ? "quote_lineage"
                    : scenario.Contains("initial_datasets", StringComparison.Ordinal) ? "initial_datasets"
                    : scenario.Contains("hash", StringComparison.Ordinal) ? "initial_hash"
                    : scenario.Contains("changes_file", StringComparison.Ordinal) ? "changes_file"
                    : scenario.StartsWith("initial_", StringComparison.Ordinal) ? "file" : "quote";
                if (error is not InvalidDataException
                    || !error.Message.Contains(field, StringComparison.Ordinal)
                    || error.Message.Contains("VERY_SENSITIVE_LINEAGE_VALUE", StringComparison.Ordinal)
                    || error.Message.Contains("lineage/changes/", StringComparison.Ordinal))
                    failures.Add($"{dialect}:{scenario}={error?.GetType().Name ?? "accepted"} expected {field}");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static void MutateLineageIndex(JsonObject index, string scenario)
    {
        index["future_index_metadata"] = "VERY_SENSITIVE_LINEAGE_VALUE";
        var quote = index["quote_lineage"]![0]!.AsObject();
        quote["future_entry_metadata"] = "VERY_SENSITIVE_LINEAGE_VALUE";
        var initial = index["initial_datasets"]![0]!.AsObject();
        switch (scenario)
        {
            case "missing_quote_lineage": index.Remove("quote_lineage"); break;
            case "null_quote_lineage": index["quote_lineage"] = null; break;
            case "wrong_quote_lineage": index["quote_lineage"] = new JsonObject(); break;
            case "missing_initial_datasets": index.Remove("initial_datasets"); break;
            case "null_initial_datasets": index["initial_datasets"] = null; break;
            case "wrong_initial_datasets": index["initial_datasets"] = new JsonObject(); break;
            case "missing_schema_version": index.Remove("schema_version"); break;
            case "null_schema_version": index["schema_version"] = null; break;
            case "future_schema_version": index["schema_version"] = 99; break;
            case "wrong_schema_version": index["schema_version"] = new JsonObject { ["value"] = "VERY_SENSITIVE_LINEAGE_VALUE" }; break;
            case "empty_quote_lineage": index["quote_lineage"] = new JsonArray(); break;
            case "empty_initial_datasets":
                index["initial_datasets"] = new JsonArray();
                foreach (var item in index["quote_lineage"]!.AsArray()) item!["initial_file"] = null;
                break;
            case "initial_missing_file": initial.Remove("file"); break;
            case "initial_null_file": initial["file"] = null; break;
            case "initial_wrong_file": initial["file"] = new JsonObject(); break;
            case "initial_missing_hash": initial.Remove("initial_hash"); break;
            case "initial_null_hash": initial["initial_hash"] = null; break;
            case "initial_wrong_hash": initial["initial_hash"] = new JsonObject(); break;
            case "unreferenced_initial_missing_hash":
                quote["initial_file"] = null;
                initial.Remove("initial_hash");
                break;
            case "quote_missing_changes_file": quote.Remove("changes_file"); break;
            case "quote_null_changes_file": quote["changes_file"] = null; break;
            case "quote_missing_index": quote.Remove("quote"); break;
            case "quote_null_index": quote["quote"] = null; break;
            case "quote_wrong_index_type": quote["quote"] = new JsonObject(); break;
            case "missing_change_count": quote.Remove("change_count"); break;
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task InvalidLineageIndexPrecedesLineageReadsAndPreservesOpenState(bool native, bool later)
    {
        var persistence = new StatePersistence(CreateRegistry());
        var source = ReadGoldenContainer();
        if (native) source = await persistence.SaveStateBytesAsync(await persistence.LoadStateBytesAsync(source));
        var initial = InitialParquetEntry(source);
        var broken = RewriteGoldenContainer(source, "lineage/index.json", index =>
        {
            if (later)
            {
                var entries = index["quote_lineage"]!.AsArray();
                var invalid = entries[0]!.DeepClone().AsObject();
                invalid.Remove("changes_file");
                entries.Add(invalid);
            }
            else index.Remove("quote_lineage");
            index["future_index_metadata"] = "VERY_SENSITIVE_LINEAGE_VALUE";
        });
        if (!later) broken = RewriteGoldenContainer(broken, omittedEntry: initial);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => persistence.LoadStateBytesAsync(broken));
        Assert.Contains(later ? "changes_file" : "quote_lineage", error.Message);
        Assert.DoesNotContain("VERY_SENSITIVE_LINEAGE_VALUE", error.ToString());
        Assert.DoesNotContain(initial, error.ToString());

        var codec = new ProgressFileCodec(persistence, new ProgressFileLimits
        {
            MaximumUploadBytes = 67108864,
            MaximumExpandedBytes = 268435456,
            MaximumParquetRows = 1000000
        });
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var current = new AppState(CreateRegistry());
        var original = current.ActiveQuote;
        var repository = new ProgressFileTestRepository(database.CreateRepository());
        var session = new LocalAutosaveSession(current, repository);
        await session.SaveAsync();
        var before = session.Current;
        var originalLineage = original.Members.Lineage;
        repository.BeforeSave = _ => throw new InvalidOperationException("Unexpected candidate save.");
        using var open = new MemoryStream(broken);
        await Assert.ThrowsAsync<ProgressFileException>(() => new ProgressFileService(current, codec, session).OpenAsync(open));
        Assert.Same(original, current.ActiveQuote);
        Assert.Same(originalLineage, current.ActiveQuote.Members.Lineage);
        Assert.Equal(before, session.Current);
    }

    [Fact]
    public async Task PythonGoldenDamagedLineageDoesNotExposeEntryOrPaths()
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            "lineage/index.json",
            index =>
            {
                var entry = index["quote_lineage"]![0]!.AsObject();
                entry["source_dataset_id"] = "s";
                entry["quote_dataset_id"] = "q";
                entry["derived_from_dataset_id"] = null;
                entry["lineage_status"] = "x";
                entry["created_at"] = "t";
                entry["initial_file"] = null;
                entry["change_count"] = 2;
                entry["final_snapshot"] = null;
            });

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal("state_persistence: damaged version-3 lineage entry", exception.Message);
        Assert.DoesNotContain("lineage/changes/", exception.ToString());
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public async Task PythonGoldenMissingChangeCountDefaultsToActualCount()
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            "lineage/index.json",
            index =>
            {
                var quoteLineage = index["quote_lineage"]!.AsArray();
                var first = quoteLineage[0]!.AsObject();
                Assert.True(first.Remove("change_count"));
            });

        var restored = await new StatePersistence(
            CreateRegistry()).LoadStateBytesAsync(bytes);

        var lineage = Assert.IsType<QuoteLineage>(
            restored.Quotes[0].Members.Lineage);
        Assert.Single(lineage.Changes);
        Assert.True(MemberLineage.VerifyChangeEvents(lineage));
    }

    [Fact]
    public async Task PythonGoldenMissingStateEntryPreservesWrappedKeyError()
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            omittedEntry: "state.json");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: not a readable save container "
            + "(KeyError: There is no item named 'state.json' in the archive)",
            exception.Message);

        var cause = Assert.IsType<KeyNotFoundException>(
            exception.InnerException);

        Assert.Equal(
            "There is no item named 'state.json' in the archive",
            cause.Message);
    }

    [Fact]
    public async Task PythonGoldenMissingJsonValuePreservesJsonDecodeError()
    {
        var bytes = RewriteGoldenContainerEntry(
            ReadGoldenContainer(),
            "state.json",
            System.Text.Encoding.UTF8.GetBytes("{\"a\":"));

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: not a readable save container "
            + "(JSONDecodeError: Expecting value: line 1 column 6 (char 5))",
            exception.Message);
        Assert.IsAssignableFrom<System.Text.Json.JsonException>(
            exception.InnerException);
    }

    [Fact]
    public async Task PythonGoldenEmptyStateJsonPreservesJsonDecodeError()
    {
        var bytes = RewriteGoldenContainerEntry(
            ReadGoldenContainer(),
            "state.json",
            Array.Empty<byte>());

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: not a readable save container "
            + "(JSONDecodeError: Expecting value: line 1 column 1 (char 0))",
            exception.Message);
        Assert.IsAssignableFrom<System.Text.Json.JsonException>(
            exception.InnerException);
    }

    [Theory]
    [InlineData("FF", "byte 0xff in position 0: invalid start byte")]
    [InlineData("E228A1", "byte 0xe2 in position 0: invalid continuation byte")]
    [InlineData("E282", "bytes in position 0-1: unexpected end of data")]
    public async Task PythonGoldenInvalidUtf8StatePreservesWrappedDecodeError(
        string hex, string detail)
    {
        var bytes = RewriteGoldenContainerEntry(
            ReadGoldenContainer(),
            "state.json",
            Convert.FromHexString(hex));

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: not a readable save container "
            + $"(UnicodeDecodeError: 'utf-8' codec can't decode {detail})",
            exception.Message);
        Assert.IsType<System.Text.DecoderFallbackException>(exception.InnerException);
    }

    [Fact]
    public async Task PythonGoldenMalformedStateJsonPreservesJsonDecodeError()
    {
        var bytes = RewriteGoldenContainerEntry(
            ReadGoldenContainer(),
            "state.json",
            System.Text.Encoding.UTF8.GetBytes("{not json"));

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: not a readable save container "
            + "(JSONDecodeError: Expecting property name enclosed in double quotes: "
            + "line 1 column 2 (char 1))",
            exception.Message);
        Assert.IsAssignableFrom<System.Text.Json.JsonException>(exception.InnerException);
    }

    [Fact]
    public async Task PythonGoldenTrailingObjectCommaPreservesJsonDecodeError()
    {
        var bytes = RewriteGoldenContainerEntry(
            ReadGoldenContainer(),
            "state.json",
            System.Text.Encoding.UTF8.GetBytes("{\"a\": 1,}"));

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: not a readable save container "
            + "(JSONDecodeError: Expecting property name enclosed in double quotes: "
            + "line 1 column 9 (char 8))",
            exception.Message);
        Assert.IsAssignableFrom<System.Text.Json.JsonException>(exception.InnerException);
    }

    [Fact]
    public async Task PythonGoldenNullMemberEntryPreservesWrappedTypeError()
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            "state.json",
            envelope => envelope["members"] = new JsonArray { null });

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: damaged container, member entry None "
            + "(TypeError: 'NoneType' object is not subscriptable)",
            exception.Message);
        Assert.IsType<InvalidOperationException>(
            exception.InnerException);
        Assert.Equal(
            "'NoneType' object is not subscriptable",
            exception.InnerException!.Message);
    }

    [Fact]
    public async Task PythonGoldenNullLineageEntryRejectsWithStructuralError()
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            "lineage/index.json",
            index => index["quote_lineage"] = new JsonArray { null });

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal("state_persistence: invalid quote lineage entry: expected object", exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(-3)]
    public async Task PythonGoldenOutOfRangeMemberQuotePreservesWrappedIndexError(int quoteIndex)
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            "state.json",
            envelope => envelope["members"]![0]!["quote"] = quoteIndex);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            $"state_persistence: damaged container, member entry {{'quote': {quoteIndex}, "
            + "'sheet': 'Member Data', 'file': 'members/q0_s0.parquet', 'rows': 40} "
            + "(IndexError: list index out of range)",
            exception.Message);
        Assert.IsType<ArgumentOutOfRangeException>(exception.InnerException);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    public async Task PythonGoldenStringMemberQuotePreservesWrappedTypeError(string quoteIndex)
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            "state.json",
            envelope => envelope["members"]![0]!["quote"] = quoteIndex);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: damaged container, member entry "
            + $"{{'quote': '{quoteIndex}', 'sheet': 'Member Data', "
            + "'file': 'members/q0_s0.parquet', 'rows': 40} "
            + "(TypeError: list indices must be integers or slices, not str)",
            exception.Message);
        var cause = Assert.IsType<InvalidOperationException>(exception.InnerException);
        Assert.Equal("list indices must be integers or slices, not str", cause.Message);
    }

    [Fact]
    public async Task PythonGoldenMissingMemberFilePrecedesStringQuoteError()
    {
        var altered = RewriteGoldenContainer(
            ReadGoldenContainer(),
            "state.json",
            envelope => envelope["members"]![0]!["quote"] = "0");
        var bytes = RewriteGoldenContainer(altered, omittedEntry: "members/q0_s0.parquet");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: damaged container, member entry "
            + "{'quote': '0', 'sheet': 'Member Data', 'file': 'members/q0_s0.parquet', 'rows': 40} "
            + "(KeyError: \"There is no item named 'members/q0_s0.parquet' in the archive\")",
            exception.Message);
        Assert.IsType<KeyNotFoundException>(exception.InnerException);
    }

    [Fact]
    public async Task PythonGoldenMemberRowCountMismatchIsNotWrapped()
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            "state.json",
            envelope =>
            {
                var members = envelope["members"]!.AsArray();
                var first = members[0]!.AsObject();
                first["rows"] = first["rows"]!.GetValue<int>() + 1;
            });

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "members/q0_s0.parquet has 40 rows, expected 41",
            exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public async Task PythonGoldenMissingMemberFilePreservesWrappedKeyError()
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            omittedEntry: "members/q0_s0.parquet");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: damaged container, member entry "
            + "{'quote': 0, 'sheet': 'Member Data', 'file': 'members/q0_s0.parquet', 'rows': 40} "
            + "(KeyError: \"There is no item named 'members/q0_s0.parquet' in the archive\")",
            exception.Message);
        var cause = Assert.IsType<KeyNotFoundException>(exception.InnerException);
        Assert.Equal("There is no item named 'members/q0_s0.parquet' in the archive", cause.Message);
    }

    [Fact]
    public async Task PythonGoldenMissingPayloadPreservesKeyError()
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            "state.json",
            envelope => envelope.Remove("payload"));

        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal("'payload'", exception.Message);
    }

    [Fact]
    public async Task PythonGoldenStringLineageSchemaIsRejectedSafely()
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            "lineage/index.json",
            index => index["schema_version"] = "2");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal(
            "state_persistence: invalid lineage index schema_version; supported version is 1",
            exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public async Task PythonGoldenMissingLineageIndexRejectsSafely()
    {
        var bytes = RewriteGoldenContainer(
            ReadGoldenContainer(),
            omittedEntry: "lineage/index.json");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal("state_persistence: unreadable lineage index", exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public async Task PythonGoldenMalformedLineageIndexRejectsSafely()
    {
        var bytes = RewriteGoldenContainerEntry(
            ReadGoldenContainer(),
            "lineage/index.json",
            System.Text.Encoding.UTF8.GetBytes("{not json"));

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => new StatePersistence(CreateRegistry()).LoadStateBytesAsync(bytes));

        Assert.Equal("state_persistence: unreadable lineage index", exception.Message);
        Assert.Null(exception.InnerException);
    }

    private static byte[] RewriteGoldenContainerEntry(
        byte[] source,
        string replacementEntry,
        byte[] replacementBytes)
    {
        using var input = new ZipArchive(
            new MemoryStream(source, writable: false), ZipArchiveMode.Read);
        using var outputStream = new MemoryStream();
        using (var output = new ZipArchive(
                   outputStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                using var entryStream = entry.Open();
                using var content = new MemoryStream();
                entryStream.CopyTo(content);
                var bytes = entry.FullName == replacementEntry
                    ? replacementBytes
                    : content.ToArray();
                var compression = entry.FullName.EndsWith(
                    ".parquet", StringComparison.Ordinal)
                    ? CompressionLevel.NoCompression
                    : CompressionLevel.Optimal;
                using var destination = output.CreateEntry(
                    entry.FullName, compression).Open();
                destination.Write(bytes);
            }
        }

        return outputStream.ToArray();
    }

    private static byte[] RewriteGoldenContainer(
        byte[] source,
        string? jsonEntry = null,
        Action<JsonObject>? update = null,
        string? omittedEntry = null)
    {
        using var input = new ZipArchive(
            new MemoryStream(source, writable: false), ZipArchiveMode.Read);
        using var outputStream = new MemoryStream();
        using (var output = new ZipArchive(
                   outputStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                if (entry.FullName == omittedEntry)
                {
                    continue;
                }

                using var entryStream = entry.Open();
                using var content = new MemoryStream();
                entryStream.CopyTo(content);
                var bytes = content.ToArray();
                if (entry.FullName == jsonEntry)
                {
                    var json = JsonNode.Parse(bytes)!.AsObject();
                    update!(json);
                    bytes = System.Text.Encoding.UTF8.GetBytes(json.ToJsonString());
                }

                var compression = entry.FullName.EndsWith(
                    ".parquet", StringComparison.Ordinal)
                    ? CompressionLevel.NoCompression
                    : CompressionLevel.Optimal;
                using var destination = output.CreateEntry(
                    entry.FullName, compression).Open();
                destination.Write(bytes);
            }
        }

        return outputStream.ToArray();
    }

    private static AppState CreatePopulatedState()
    {
        var state = new AppState(CreateRegistry());
        state.Categories.Restore(
        [
            (new CategoryId(1003), "First"),
            (new CategoryId(1001), "Café")
        ]);
        state.Summary["label"] = JsonValue.Create("Résumé");
        PopulateQuote(state.Quotes[0]);
        var second = state.AddQuote();
        second.Rename("Renewal");
        state.SetActive(1);
        return state;
    }

    private static void PopulateQuote(Quote quote)
    {
        quote.SetScheme(new Scheme
        {
            Details = new SchemeDetails
            {
                SchemeName = "Parity",
                EffectiveDateOfData = new DateOnly(2026, 3, 1)
            },
            Commission = new CommissionSettings
            {
                PercentageApplied = 0.82m,
                IncludeVat = true
            },
            Rating = new RatingSelections { PrimaryIndustry = "Synthetic" }
        });
        quote.SchemeCodes["GLA"] = "G-1";
        quote.PreferredVariants["GLA"] = "variant-a";
        quote.SetAllocated("GLA", new CategoryId(1003), true);
        quote.Selection!.Set("GLA", "custom");
        quote.SetLocked("GLA", new CategoryId(1001), true);
        quote.PremiumRefund.Enabled = true;
        quote.PremiumRefund.Applies["GLA"] = true;
        AddProductCategory(quote);
        AddBenefitValues(quote);
        AddMemberValues(quote);
    }

    private static void AddProductCategory(Quote quote)
    {
        var category = new ProductRuleCategory
        {
            HasVariantField = true,
            Variant = "category-variant"
        };
        category.SetFieldValue("category_name", ProductFieldValue.FromText("Legacy GLA"));
        category.SetFieldValue("text_field", ProductFieldValue.FromText("text"));
        category.SetFieldValue("boolean_field", ProductFieldValue.FromBoolean(true));
        category.SetFieldValue("integer_field", ProductFieldValue.FromInteger(23));
        category.SetFieldValue("number_field", ProductFieldValue.FromNumber(12.5m));
        category.SetFieldValue("empty_field", null);
        quote.SetBenefit("GLA", new CategoryId(1003), category);
    }

    private static void AddBenefitValues(Quote quote)
    {
        quote.Benefits.SetBenefitCell("GIP", new CategoryId(1003),
            new GipTipBenefit { Initial = new PeriodDef { DisabilityType = "Own Occupation" } });
        quote.Benefits.SetBenefitDetail("Extended Family Cover", new CategoryId(1001),
            new ExtFcBenefit { ParentBands = [new AgeBand { StartAge = 30, EndAge = 64, Cover = 13500m }] });
        quote.Benefits.SetBenefitDetail("GLA", new CategoryId(1003),
            new OrbProductDetail { BenefitStructure = "salary multiple" });
    }

    private static void AddMemberValues(Quote quote)
    {
        var row = new MemberRow
        {
            Name = "Synthetic Member",
            MemberId = "SYN-1",
            Salary = 42000,
            Nra = 62.5m,
            MemberRowId = "row-1",
            SourceRowNumber = 2,
            RowOrigin = "csv_import",
            Computed = new JsonObject { ["cached"] = true }
        };
        quote.Members.SetSheetRows("Member Data", []);
        quote.Members.SetSheetRows("Future Sheet", [row]);
        quote.Members.Lineage = new QuoteLineage
        {
            SourceDatasetId = "source-1",
            QuoteDatasetId = "quote-1",
            CreatedAt = "2026-03-01T00:00:00Z",
            InitialSnapshot = new JsonObject { ["rows"] = new JsonArray() },
            FinalSnapshot = new JsonObject { ["count"] = 1 }
        };
        quote.Members.Lineage.Changes.Add(new JsonObject
        {
            ["operation"] = "cell_change",
            ["changed_at"] = "2026-03-01T00:00:00Z"
        });
    }

    private static ProductFieldValue GetValue(ProductRuleCategory category, string key)
    {
        Assert.True(category.TryGetFieldValue(key, out var value));
        Assert.NotNull(value);
        return value.Value;
    }

    private static ProductRegistry CreateRegistry() =>
        new(RegisteredCodes.Select(code => new TestProduct(code)));

    private static readonly string[] RegisteredCodes =
    [
        "GLA", "LSDB", "CI", "Spouse - GLA", "Spouse - LSDB", "FC", "GIP", "TIP",
        "Terminal Illness Cover", "Accidental Death", "Accidental Disability", "Dismemberment",
        "Spouses & Children's Income Cover", "Education", "Extended Family Cover"
    ];

    private sealed class TestProduct(string code) : Product
    {
        private static readonly IReadOnlyList<FieldSpec> ProductFields =
        [
            new("text_field", "Text", "Test", "text"),
            new("boolean_field", "Boolean", "Test", "boolean"),
            new("integer_field", "Integer", "Test", "integer"),
            new("number_field", "Number", "Test", "number"),
            new("empty_field", "Empty", "Test", "text")
        ];

        public override string Code => code;
        public override IReadOnlyList<FieldSpec> Fields => ProductFields;
        public override IProductCategoryData New() =>
            new ProductRuleCategory { HasVariantField = true };
    }
}
