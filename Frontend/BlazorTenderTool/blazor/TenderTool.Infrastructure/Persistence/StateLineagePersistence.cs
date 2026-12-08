#nullable enable

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;

namespace TenderTool.Infrastructure.Persistence;

internal sealed class StateLineagePersistence(
    StateContainer container,
    LineageStore lineageStore)
{

    private sealed record SaveInitialContext(
        Dictionary<string, byte[]> Blobs,
        JsonObject Index,
        Dictionary<string, SharedInitial> Shared,
        CancellationToken CancellationToken);

    private sealed record RestoreContext(
        StateContainer Container,
        StateContainer.OpenedContainer Opened,
        AppState State,
        IReadOnlyDictionary<string, JsonObject> Metadata,
        Dictionary<string, JsonObject> Cache,
        CancellationToken CancellationToken);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public async Task<SaveDocument> PrepareSaveAsync(
        AppState state,
        StateDocument.AppStateDocument document,
        CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToNode(document, JsonOptions)!.AsObject();
        var blobs = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var memberEntries = new List<StateContainerDocument.MemberEntry>();
        var lineageIndex = StateContainerDocument.NewLineageIndex();
        var sharedInitials = new Dictionary<string, SharedInitial>(StringComparer.Ordinal);

        for (var quoteIndex = 0; quoteIndex < state.Quotes.Count; quoteIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var quote = state.Quotes[quoteIndex];
            memberEntries.AddRange(await container.WriteMemberEntriesAsync(
                quote, quoteIndex, blobs, cancellationToken));
            var lineage = EnsureLineage(quote);
            StateContainerDocument.CaptureAndVerifyFinal(quote, quoteIndex, lineage);
            var initialFile = await AddInitialAsync(
                quoteIndex,
                lineage,
                new SaveInitialContext(
                    blobs,
                    lineageIndex,
                    sharedInitials,
                    cancellationToken));
            var changesFile = await AddChangesAsync(quoteIndex, lineage, blobs, cancellationToken);
            StateContainerDocument.AddQuoteLineage(
                lineageIndex, quoteIndex, lineage, initialFile, changesFile);
            StateContainerDocument.StripExternalData(payload, quoteIndex, lineage);
        }

        var envelope = new StateContainerDocument
        {
            SaveFormatVersion = 3,
            Payload = JsonSerializer.SerializeToElement(payload),
            Members = memberEntries
        };
        return new SaveDocument(envelope, lineageIndex, blobs);
    }

    public async Task RestoreAsync(
        StateContainer container,
        StateContainer.OpenedContainer opened,
        AppState state,
        int version,
        CancellationToken cancellationToken)
    {
        await container.RestoreMemberEntriesAsync(opened, state, cancellationToken);
        if (version == 2)
        {
            LegacyPythonStateAdapter.EstablishLegacyBaseline(state);
            return;
        }

        await RestoreV3Async(container, opened, state, cancellationToken);
    }

    private async Task<string?> AddInitialAsync(
        int quoteIndex,
        QuoteLineage lineage,
        SaveInitialContext context)
    {
        var snapshot = lineage.InitialSnapshot as JsonObject;
        if (snapshot is null)
        {
            return null;
        }

        if (!MemberLineage.VerifyInitialSnapshot(lineage))
        {
            throw new InvalidDataException(
                $"state_persistence: quote {quoteIndex} Initial snapshot failed hash verification");
        }

        var sourceId = lineage.SourceDatasetId;
        var hash = snapshot["initial_hash"]?.GetValue<string>() ?? string.Empty;
        if (context.Shared.TryGetValue(sourceId, out var existing))
        {
            if (!string.Equals(existing.Hash, hash, StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    $"state_persistence: source dataset '{sourceId}' has conflicting Initial hashes");
            }

            return existing.File;
        }

        var file = $"lineage/initial/{sourceId}.parquet";
        var rows = ReadInitialRecords(snapshot["rows"] as JsonArray);
        context.Blobs.Add(file, await lineageStore.InitialRecordsToParquetBytesAsync(rows, context.CancellationToken));
        StateContainerDocument.AddInitialMetadata(context.Index, snapshot, file);
        context.Shared.Add(sourceId, new SharedInitial(hash, file));
        return file;
    }

    private async Task<string> AddChangesAsync(
        int quoteIndex,
        QuoteLineage lineage,
        Dictionary<string, byte[]> blobs,
        CancellationToken cancellationToken)
    {
        var file = $"lineage/changes/q{quoteIndex}.parquet";
        blobs.Add(file, await lineageStore.ChangesToParquetBytesAsync(lineage.Changes, cancellationToken));
        return file;
    }

    private async Task RestoreV3Async(
        StateContainer container,
        StateContainer.OpenedContainer opened,
        AppState state,
        CancellationToken cancellationToken)
    {
        var index = StateContainerDocument.ReadLineageIndex(container, opened);
        ValidateIndexEntries(index);
        var metadata = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var node in index["initial_datasets"]!.AsArray())
        {
            var item = node!.AsObject();
            if (!metadata.TryAdd(item["file"]!.GetValue<string>(), item))
                throw new InvalidDataException("state_persistence: duplicate initial dataset file");
        }
        var cache = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var node in index["quote_lineage"]!.AsArray())
        {
            var entry = node!.AsObject();
            try
            {
                await RestoreQuoteLineageAsync(
                    entry,
                    new RestoreContext(
                        container,
                        opened,
                        state,
                        metadata,
                        cache,
                        cancellationToken));
            }
            catch (Exception exception) when (StateContainerDocument.IsRestoreError(exception))
            {
                throw StateContainerDocument.DamagedLineage(exception);
            }
        }
    }

    private static void ValidateIndexEntries(JsonObject index)
    {
        var referenced = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in index["quote_lineage"]!.AsArray())
        {
            var entry = node as JsonObject
                ?? throw new InvalidDataException("state_persistence: invalid quote lineage entry: expected object");
            if (entry["quote"] is not JsonValue quote || !quote.TryGetValue<int>(out _))
                throw new InvalidDataException("state_persistence: invalid quote lineage field 'quote': expected integer");
            RequireIndexString(entry, "changes_file", "quote lineage");
            RequireIndexString(entry, "source_dataset_id", "quote lineage");
            RequireIndexString(entry, "quote_dataset_id", "quote lineage");
            RequireIndexString(entry, "created_at", "quote lineage");
            if (entry["initial_file"] is not null)
            {
                var file = RequireIndexString(entry, "initial_file", "quote lineage");
                if (!string.IsNullOrEmpty(file)) referenced.Add(file);
            }
        }
        foreach (var node in index["initial_datasets"]!.AsArray())
        {
            var entry = node as JsonObject
                ?? throw new InvalidDataException("state_persistence: invalid initial dataset entry: expected object");
            var file = RequireIndexString(entry, "file", "initial dataset");
            if (referenced.Contains(file)) RequireIndexString(entry, "initial_hash", "initial dataset");
        }
    }

    private static string RequireIndexString(JsonObject entry, string field, string scope) =>
        entry[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text
            : throw new InvalidDataException($"state_persistence: invalid {scope} field '{field}': expected string");

    private async Task RestoreQuoteLineageAsync(
        JsonObject entry,
        RestoreContext context)
    {
        var quoteIndex = entry["quote"]!.GetValue<int>();
        var quote = context.State.Quotes[quoteIndex];
        var initialFile = entry["initial_file"]?.GetValue<string>();
        var initial = string.IsNullOrEmpty(initialFile)
            ? null
            : await ReadInitialAsync(initialFile, context);
        var changes = await lineageStore.ChangesFromParquetBytesAsync(
            context.Container.Read(context.Opened, entry["changes_file"]!.GetValue<string>()), context.CancellationToken);
        var expected = entry["change_count"] is JsonValue count
            ? count.GetValue<int>()
            : changes.Count;
        if (changes.Count != expected)
        {
            throw new InvalidDataException(
                $"change file '{entry["changes_file"]}' has {changes.Count} events, expected {expected}");
        }

        quote.Members.Lineage = StateContainerDocument.RestoreQuoteLineage(entry, initial, changes);
        VerifyRestoredLineage(quote, quoteIndex);
    }

    private async Task<JsonObject> ReadInitialAsync(
        string file,
        RestoreContext context)
    {
        if (context.Cache.TryGetValue(file, out var cached))
        {
            return (JsonObject)cached.DeepClone();
        }

        var bytes = context.Container.Read(context.Opened, file);
        var records = await lineageStore.InitialRecordsFromParquetBytesAsync(bytes, context.CancellationToken);
        var actualHash = await lineageStore.InitialHashFromParquetBytesAsync(bytes, context.CancellationToken);
        if (!context.Metadata.TryGetValue(file, out var initialMetadata))
        {
            throw new InvalidDataException($"missing Initial context.Metadata for '{file}'");
        }

        if (!string.Equals(actualHash, initialMetadata["initial_hash"]!.GetValue<string>(), StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Initial hash mismatch for '{file}'");
        }

        var snapshot = StateContainerDocument.MetadataWithoutFile(initialMetadata);
        snapshot["rows"] = new JsonArray(records.Select(SerializeRecord).ToArray());
        context.Cache.Add(file, snapshot);
        return (JsonObject)snapshot.DeepClone();
    }

    private static void VerifyRestoredLineage(Quote quote, int quoteIndex)
    {
        var lineage = quote.Members.Lineage!;
        if (!MemberLineage.VerifyChangeEvents(lineage))
        {
            throw new InvalidDataException(
                $"change-event integrity failed after restore for quote {quoteIndex}");
        }

        if (lineage.FinalSnapshot is not null
            && !MemberLineage.VerifyFinalSnapshot(lineage, StateContainerDocument.MemberBookFor(quote)))
        {
            throw new InvalidDataException(
                $"Final member-book integrity failed after restore for quote {quoteIndex}");
        }
    }

    private static QuoteLineage EnsureLineage(Quote quote)
    {
        var lineage = quote.Members.Lineage ?? MemberLineage.NewQuoteLineage();
        quote.Members.Lineage = MemberLineage.EnsureQuoteLineage(lineage);
        return quote.Members.Lineage;
    }

    private static List<MemberRowRecord> ReadInitialRecords(JsonArray? rows) =>
        (rows ?? []).Select(node =>
        {
            var row = node?.Deserialize<StateDocument.MemberRowDocument>(JsonOptions)
                ?? throw new InvalidDataException("state_persistence: malformed Initial member row.");
            return ToRecord(row);
        }).ToList();

    private static MemberRowRecord ToRecord(StateDocument.MemberRowDocument row) =>
        new(row.Name, row.MemberId, row.Gender, row.Dob, row.Salary, row.Status, row.DateOfDisability,
            row.GlaCat, row.FcCat, row.GipCat, row.TipCat, row.MaritalStatus, row.DobFlag, row.SalFlag,
            row.MasterFlag, row.Comment, row.MemberRowId, row.SourceRowNumber, row.RowOrigin,
            row.ParentMemberRowId, row.CategoryFlag, row.Nra, row.HccWaiver, row.WaiverPct);

    private static JsonObject SerializeRecord(MemberRowRecord record)
    {
        var row = JsonSerializer.SerializeToNode(record, JsonOptions)!.AsObject();
        // Preserve float identity (including integral doubles) for Python-compatible lineage hashes.
        row["salary"] = JsonValue.Create(record.Salary);
        row["waiver_pct"] = JsonValue.Create(record.WaiverPct);
        return row;
    }

    private sealed record SharedInitial(string Hash, string File);

    internal sealed record SaveDocument(
        StateContainerDocument Envelope,
        JsonObject LineageIndex,
        Dictionary<string, byte[]> Blobs);
}
