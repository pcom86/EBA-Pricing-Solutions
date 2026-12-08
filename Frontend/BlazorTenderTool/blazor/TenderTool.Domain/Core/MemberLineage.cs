#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TenderTool.Domain.Core;

public static class MemberLineage
{
    public const int LineageSchemaVersion = 1;
    public const string RowOriginCsvImport = "csv_import";
    public const string RowOriginClipboardPaste = "clipboard_paste";
    public const string RowOriginManualEntry = "manual_entry";
    public const string RowOriginQuoteCopy = "quote_copy";
    public const string RowOriginMasterDerived = "master_derived";
    public const string RowOriginLegacyBaseline = "legacy_baseline";
    public const string OperationCellChange = "cell_change";
    public const string OperationSuggestionDecision = "suggestion_decision";
    public const string OperationRowAdded = "row_added";
    public const string OperationRowRemoved = "row_removed";
    public const string OperationDuplicateRowRemoved = "duplicate_row_removed";
    public const string OperationSheetCleared = "sheet_cleared";
    public const string OperationSheetImported = "sheet_imported";
    public const string OperationSheetDerived = "sheet_derived";
    public const string OperationMemberBookCopied = "member_book_copied";
    public const string DecisionManualChange = "manual_change";
    public const string DecisionAccepted = "accepted";
    public const string DecisionRejected = "rejected";
    public const string DecisionEdited = "edited";
    public const string ChangeSourceManualEdit = "manual_edit";
    public const string ChangeSourceSuggestedFix = "suggested_fix";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly IComparer<string> PythonUnicodeComparer =
        Comparer<string>.Create(ComparePythonUnicode);

    public static string NewId(string? prefix)
    {
        var clean = (string.IsNullOrEmpty(prefix) ? "id" : prefix)
            .Trim()
            .ToLowerInvariant()
            .Replace(" ", "_", StringComparison.Ordinal);
        return $"{clean}_{Guid.NewGuid():N}";
    }

    public static string UtcNowText()
    {
        return DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
    }

    public static string NewSourceDatasetId() => NewId("dataset");

    public static string NewQuoteDatasetId() => NewId("quote_dataset");

    public static string NewMemberRowId() => NewId("member_row");

    public static string NewEventId() => NewId("event");

    public static bool SubstantiveRow(object? row)
    {
        return row switch
        {
            null => false,
            IMemberLineageRow memberRow => !memberRow.IsBlank(),
            _ => true
        };
    }

    public static string? EnsureMemberIdentity(
        IMemberLineageRow? row,
        string? rowOrigin,
        object? sourceRowNumber = null,
        string? parentMemberRowId = null)
    {
        if (!SubstantiveRow(row))
        {
            return null;
        }

        if (!IsValidRowOrigin(rowOrigin))
        {
            throw new ArgumentException($"Unsupported member row origin: {PythonRepr(rowOrigin)}", paramName: null);
        }

        var existing = (row!.MemberRowId ?? string.Empty).Trim();
        if (existing.Length == 0)
        {
            row.MemberRowId = NewMemberRowId();
        }

        if (string.IsNullOrWhiteSpace(row.RowOrigin))
        {
            row.RowOrigin = rowOrigin;
        }

        if (sourceRowNumber is not null && !row.SourceRowNumber.HasValue)
        {
            if (sourceRowNumber is bool)
            {
                throw new ArgumentException("source_row_number must be an integer or None", paramName: null);
            }

            row.SourceRowNumber = ToSourceRowNumber(sourceRowNumber);
        }

        if (!string.IsNullOrEmpty(parentMemberRowId) &&
            !string.IsNullOrWhiteSpace(row.ParentMemberRowId))
        {
            return row.MemberRowId;
        }

        if (!string.IsNullOrEmpty(parentMemberRowId))
        {
            row.ParentMemberRowId = parentMemberRowId;
        }

        return row.MemberRowId;
    }

    public static int EnsureMemberIdentities(
        IEnumerable<IMemberLineageRow?> rows,
        string? rowOrigin,
        int? sourceRowStart = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var allocated = 0;
        var index = 0;
        foreach (var row in rows)
        {
            var before = (row?.MemberRowId ?? string.Empty).Trim();
            int? sourceNumber = sourceRowStart.HasValue ? sourceRowStart.Value + index : null;
            var result = EnsureMemberIdentity(row, rowOrigin, sourceNumber);
            var after = (row?.MemberRowId ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(result) && before.Length == 0 && after.Length > 0)
            {
                allocated++;
            }

            index++;
        }

        return allocated;
    }

    public static QuoteLineage NewQuoteLineage(
        string? sourceDatasetId = null,
        string? quoteDatasetId = null,
        string? derivedFromDatasetId = null,
        string? lineageStatus = "active")
    {
        return new QuoteLineage
        {
            SourceDatasetId = string.IsNullOrEmpty(sourceDatasetId) ? NewSourceDatasetId() : sourceDatasetId,
            QuoteDatasetId = string.IsNullOrEmpty(quoteDatasetId) ? NewQuoteDatasetId() : quoteDatasetId,
            DerivedFromDatasetId = derivedFromDatasetId,
            LineageStatus = lineageStatus is null ? "None" : lineageStatus,
            CreatedAt = UtcNowText()
        };
    }

    public static QuoteLineage EnsureQuoteLineage(QuoteLineage? lineage)
    {
        if (lineage is null)
        {
            return NewQuoteLineage();
        }

        var sourceDatasetId = string.IsNullOrEmpty(lineage.SourceDatasetId)
            ? NewSourceDatasetId()
            : lineage.SourceDatasetId;
        var quoteDatasetId = string.IsNullOrEmpty(lineage.QuoteDatasetId)
            ? NewQuoteDatasetId()
            : lineage.QuoteDatasetId;
        if (lineage.SchemaVersion != 0
            && sourceDatasetId == lineage.SourceDatasetId
            && quoteDatasetId == lineage.QuoteDatasetId)
        {
            return lineage;
        }

        var ensured = new QuoteLineage
        {
            SchemaVersion = lineage.SchemaVersion == 0
                ? LineageSchemaVersion
                : lineage.SchemaVersion,
            SourceDatasetId = sourceDatasetId,
            QuoteDatasetId = quoteDatasetId,
            DerivedFromDatasetId = lineage.DerivedFromDatasetId,
            LineageStatus = lineage.LineageStatus,
            CreatedAt = lineage.CreatedAt ?? UtcNowText(),
            InitialSnapshot = lineage.InitialSnapshot?.DeepClone(),
            FinalSnapshot = lineage.FinalSnapshot?.DeepClone()
        };
        foreach (var item in lineage.Changes)
        {
            ensured.Changes.Add((JsonObject)item.DeepClone());
        }

        return ensured;
    }

    public static QuoteLineage BranchQuoteLineage(QuoteLineage? sourceLineage)
    {
        var sourceDatasetId = sourceLineage is not null
            && !string.IsNullOrEmpty(sourceLineage.SourceDatasetId)
                ? sourceLineage.SourceDatasetId
                : NewSourceDatasetId();
        return NewQuoteLineage(
            sourceDatasetId: sourceDatasetId,
            derivedFromDatasetId: sourceLineage?.QuoteDatasetId);
    }

    public static JsonNode? CanonicalValue(JsonNode? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is JsonObject jsonObject)
        {
            var result = new JsonObject();
            foreach (var pair in jsonObject.OrderBy(pair => pair.Key, PythonUnicodeComparer))
            {
                result[pair.Key] = CanonicalValue(pair.Value);
            }

            return result;
        }

        if (value is JsonArray jsonArray)
        {
            var result = new JsonArray();
            foreach (var item in jsonArray)
            {
                result.Add(CanonicalValue(item));
            }

            return result;
        }

        if (value is JsonValue jsonValue)
        {
            if (jsonValue.TryGetValue<double>(out var number) && double.IsNaN(number))
            {
                return null;
            }

            if (jsonValue.TryGetValue<float>(out var single) && float.IsNaN(single))
            {
                return null;
            }

            return jsonValue.DeepClone();
        }

        return value.DeepClone();
    }

    public static MemberRowRecord MemberRowRecord(MemberLineageRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new MemberRowRecord(
            row.Name,
            row.MemberId,
            row.Gender,
            row.Dob,
            row.Salary,
            row.Status,
            row.DateOfDisability,
            row.GlaCat,
            row.FcCat,
            row.GipCat,
            row.TipCat,
            row.MaritalStatus,
            row.DobFlag,
            row.SalFlag,
            row.MasterFlag,
            row.Comment,
            row.MemberRowId,
            row.SourceRowNumber,
            row.RowOrigin,
            row.ParentMemberRowId,
            row.CategoryFlag,
            row.Nra,
            row.HccWaiver,
            row.WaiverPct);
    }

    public static IReadOnlyList<MemberRowRecord> CanonicalMemberRows(IEnumerable<MemberLineageRow?> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return rows
            .Where(SubstantiveRow)
            .Select(row => MemberRowRecord((MemberLineageRow)row!))
            .ToArray();
    }

    public static string HashMemberRows(IEnumerable<MemberLineageRow?> rows)
    {
        return Sha256Json(CanonicalMemberRowsArray(rows));
    }

    private static JsonArray CanonicalMemberRowsArray(IEnumerable<MemberLineageRow?> rows)
    {
        var canonicalRows = new JsonArray();
        foreach (var row in CanonicalMemberRows(rows))
        {
            canonicalRows.Add(row.ToJsonObject());
        }

        return canonicalRows;
    }

    public static JsonObject CaptureInitialSnapshot(
        QuoteLineage lineage,
        IEnumerable<MemberLineageRow?> rows,
        string? sourceName = null,
        string? sourceType = "csv")
    {
        ArgumentNullException.ThrowIfNull(lineage);
        ArgumentNullException.ThrowIfNull(rows);
        if (lineage.InitialSnapshot is not null)
        {
            throw new InvalidOperationException(
                "Initial Member Data has already been captured for this quote lineage.");
        }

        var rowList = rows.ToArray();
        var canonicalRows = new JsonArray();
        foreach (var row in CanonicalMemberRows(rowList))
        {
            canonicalRows.Add(row.ToJsonObject());
        }

        var snapshot = new JsonObject
        {
            ["source_dataset_id"] = JsonValue.Create(lineage.SourceDatasetId),
            ["source_name"] = JsonValue.Create(sourceName),
            ["source_type"] = JsonValue.Create(sourceType ?? string.Empty),
            ["imported_at"] = JsonValue.Create(UtcNowText()),
            ["initial_row_count"] = JsonValue.Create(canonicalRows.Count),
            ["initial_hash"] = JsonValue.Create(HashMemberRows(rowList)),
            ["rows"] = canonicalRows
        };
        lineage.InitialSnapshot = snapshot;
        return snapshot;
    }

    public static bool VerifyInitialSnapshot(QuoteLineage lineage)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        if (lineage.InitialSnapshot is not JsonObject snapshot
            || snapshot["rows"] is not JsonArray rows
            || snapshot["initial_hash"] is not JsonValue hashValue
            || !hashValue.TryGetValue<string>(out var expectedHash))
        {
            return false;
        }

        return string.Equals(
            Sha256Json(rows),
            expectedHash,
            StringComparison.Ordinal);
    }

    public static JsonArray InitialSnapshotRows(QuoteLineage lineage)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        return lineage.InitialSnapshot is JsonObject snapshot
            && snapshot["rows"] is JsonArray rows
                ? (JsonArray)rows.DeepClone()
                : [];
    }

    public static JsonObject? AppendChangeEvent(
        QuoteLineage lineage,
        string? sheetName,
        string? memberRowId,
        string? fieldName,
        JsonNode? previousValue,
        JsonNode? finalValue,
        MemberChangeEventOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        var eventOptions = options ?? new MemberChangeEventOptions();
        var (rowId, field, sheet) = CellIdentity(
            memberRowId,
            fieldName,
            sheetName,
            "A stable member_row_id is required for a change event.",
            "field_name is required for a cell change event.",
            "sheet_name is required for a change event.");
        var before = NormalizeEventValue(previousValue);
        var after = NormalizeEventValue(finalValue);
        if (CanonicalJsonEquals(before, after))
        {
            return null;
        }

        var item = NewEvent(lineage);
        item["sheet_name"] = JsonValue.Create(sheet);
        item["member_row_id"] = JsonValue.Create(rowId);
        item["field_name"] = JsonValue.Create(field);
        item["operation"] = JsonValue.Create(eventOptions.Operation);
        item["previous_value"] = before;
        item["suggested_value"] = NormalizeEventValue(eventOptions.SuggestedValue);
        item["final_value"] = after;
        item["decision"] = JsonValue.Create(PythonString(eventOptions.Decision));
        item["change_source"] = JsonValue.Create(PythonString(eventOptions.ChangeSource));
        item["suggestion_source"] = OptionalString(eventOptions.SuggestionSource);
        item["rule_version"] = OptionalString(eventOptions.RuleVersion);
        item["model_version"] = OptionalString(eventOptions.ModelVersion);
        item["confidence"] = JsonValue.Create(eventOptions.Confidence);
        item["changed_at"] = JsonValue.Create(UtcNowText());
        item["metadata"] = eventOptions.EventMetadata is null
            ? new JsonObject()
            : (JsonObject)eventOptions.EventMetadata.DeepClone();
        return AppendEvent(lineage, item);
    }

    public static JsonObject AppendStructuralEvent(
        QuoteLineage lineage,
        string? operation,
        object? sheetName = null,
        object? memberRowId = null,
        object? rowOrigin = null,
        object? sourceSheet = null,
        object? sourceQuoteDatasetId = null,
        IEnumerable<string>? affectedMemberRowIds = null,
        JsonObject? metadata = null)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        if (operation is null || !StructuralOperations.Contains(operation))
        {
            throw new ArgumentException(
                $"Unsupported structural operation: {PythonRepr(operation)}",
                paramName: null);
        }

        var affectedIds = UniqueRowIds(affectedMemberRowIds);
        var rowId = PythonStrippedOrEmpty(memberRowId);
        if (rowId.Length > 0 && !affectedIds.Contains(rowId, StringComparer.Ordinal))
        {
            affectedIds.Add(rowId);
        }

        var item = NewEvent(lineage);
        item["sheet_name"] = OptionalString(sheetName);
        item["member_row_id"] = rowId.Length > 0 ? JsonValue.Create(rowId) : null;
        item["field_name"] = null;
        item["operation"] = JsonValue.Create(operation);
        item["previous_value"] = null;
        item["suggested_value"] = null;
        item["final_value"] = null;
        item["decision"] = null;
        item["change_source"] = JsonValue.Create("structural");
        item["suggestion_source"] = null;
        item["rule_version"] = null;
        item["model_version"] = null;
        item["confidence"] = null;
        item["changed_at"] = JsonValue.Create(UtcNowText());

        var eventMetadata = new JsonObject
        {
            ["row_origin"] = OptionalString(rowOrigin),
            ["source_sheet"] = OptionalString(sourceSheet),
            ["source_quote_dataset_id"] = OptionalString(sourceQuoteDatasetId)
        };
        var affectedRows = new JsonArray();
        foreach (var id in affectedIds)
        {
            affectedRows.Add(JsonValue.Create(id));
        }

        eventMetadata["affected_member_row_ids"] = affectedRows;
        if (metadata is not null)
        {
            foreach (var pair in metadata)
            {
                eventMetadata[pair.Key] = pair.Value?.DeepClone();
            }
        }

        item["metadata"] = eventMetadata;
        return AppendEvent(lineage, item);
    }

    public static JsonObject AppendSuggestionDecisionEvent(
        QuoteLineage lineage,
        string? sheetName,
        string? memberRowId,
        string? fieldName,
        JsonNode? currentValue,
        JsonNode? suggestedValue,
        JsonNode? finalValue,
        SuggestionDecisionEventOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        var eventOptions = options ?? new SuggestionDecisionEventOptions();
        if (eventOptions.Decision is not string decision
            || decision is not (DecisionAccepted or DecisionRejected or DecisionEdited))
        {
            throw new ArgumentException(
                $"Unsupported suggestion decision: {PythonRepr(eventOptions.Decision)}",
                paramName: null);
        }

        var (rowId, field, sheet) = CellIdentity(
            memberRowId,
            fieldName,
            sheetName,
            "A stable member_row_id is required for a suggestion decision.",
            "field_name is required for a suggestion decision.",
            "sheet_name is required for a suggestion decision.");
        var item = NewEvent(lineage);
        item["sheet_name"] = JsonValue.Create(sheet);
        item["member_row_id"] = JsonValue.Create(rowId);
        item["field_name"] = JsonValue.Create(field);
        item["operation"] = JsonValue.Create(OperationSuggestionDecision);
        item["previous_value"] = NormalizeEventValue(currentValue);
        item["suggested_value"] = NormalizeEventValue(suggestedValue);
        item["final_value"] = NormalizeEventValue(finalValue);
        item["decision"] = JsonValue.Create(decision);
        item["change_source"] = JsonValue.Create(ChangeSourceSuggestedFix);
        item["suggestion_source"] = OptionalString(eventOptions.SuggestionSource);
        item["rule_version"] = OptionalString(eventOptions.RuleVersion);
        item["model_version"] = OptionalString(eventOptions.ModelVersion);
        item["confidence"] = OptionalFloat(eventOptions.Confidence);
        item["changed_at"] = JsonValue.Create(UtcNowText());
        item["metadata"] = new JsonObject
        {
            ["reason"] = OptionalString(eventOptions.Reason)
        };
        return AppendEvent(lineage, item);
    }

    public static JsonArray ChangeEvents(QuoteLineage lineage)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        var events = new JsonArray();
        foreach (var item in lineage.Changes)
        {
            events.Add(item.DeepClone());
        }

        return events;
    }

    public static int ChangeEventCount(QuoteLineage lineage)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        return lineage.Changes.Count;
    }

    public static bool VerifyChangeEvents(QuoteLineage lineage)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        var changes = new JsonArray();
        foreach (var item in lineage.Changes)
        {
            changes.Add(item.DeepClone());
        }

        return VerifyChangeEvents(new JsonObject
        {
            ["quote_dataset_id"] = JsonValue.Create(lineage.QuoteDatasetId),
            ["source_dataset_id"] = JsonValue.Create(lineage.SourceDatasetId),
            ["changes"] = changes
        });
    }

    public static bool VerifyChangeEvents(JsonObject persistedLineage)
    {
        ArgumentNullException.ThrowIfNull(persistedLineage);
        if (!persistedLineage.TryGetPropertyValue("changes", out var changesNode))
        {
            return true;
        }

        if (changesNode is not JsonArray changes)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var eventNode in changes)
        {
            if (eventNode is not JsonObject item
                || !EventEnvelopeIsValid(
                    item,
                    persistedLineage["quote_dataset_id"],
                    persistedLineage["source_dataset_id"],
                    seen))
            {
                return false;
            }

            var sheet = Stripped(item["sheet_name"]);
            var rowId = Stripped(item["member_row_id"]);
            var field = Stripped(item["field_name"]);
            var operation = GetString(item["operation"]);
            var metadata = item["metadata"]!.AsObject();
            if (operation is OperationCellChange or OperationSuggestionDecision)
            {
                if (sheet.Length == 0 || rowId.Length == 0 || field.Length == 0)
                {
                    return false;
                }
            }
            else if (operation is OperationRowAdded or OperationRowRemoved or OperationDuplicateRowRemoved)
            {
                if (sheet.Length == 0 || rowId.Length == 0 || !IsNullOrEmptyString(item["field_name"]))
                {
                    return false;
                }
            }
            else if (operation is OperationSheetCleared or OperationSheetImported or OperationSheetDerived)
            {
                if (sheet.Length == 0 || !IsNullOrEmptyString(item["field_name"]))
                {
                    return false;
                }

                if (!SheetAffectedRowsAreValid(metadata))
                {
                    return false;
                }

                if (operation == OperationSheetDerived
                    && Stripped(metadata["source_sheet"]).Length == 0)
                {
                    return false;
                }
            }
            else if (operation == OperationMemberBookCopied)
            {
                if (!IsNullOrEmptyString(item["field_name"])
                    || !IsNullOrEmptyString(item["member_row_id"])
                    || Stripped(metadata["source_quote_dataset_id"]).Length == 0)
                {
                    return false;
                }
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    public static JsonObject CanonicalMemberBook(
        IReadOnlyDictionary<string, IEnumerable<MemberLineageRow?>> memberBook)
    {
        ArgumentNullException.ThrowIfNull(memberBook);
        var canonical = new JsonObject();
        foreach (var pair in memberBook.OrderBy(pair => pair.Key, PythonUnicodeComparer))
        {
            canonical[pair.Key] = CanonicalMemberRowsArray(pair.Value);
        }

        return canonical;
    }

    public static JsonObject MemberBookSheetHashes(
        IReadOnlyDictionary<string, IEnumerable<MemberLineageRow?>> memberBook)
    {
        var canonical = CanonicalMemberBook(memberBook);
        var hashes = new JsonObject();
        foreach (var pair in canonical)
        {
            hashes[pair.Key] = JsonValue.Create(Sha256Json(pair.Value));
        }

        return hashes;
    }

    public static JsonObject MemberBookSheetRowCounts(
        IReadOnlyDictionary<string, IEnumerable<MemberLineageRow?>> memberBook)
    {
        var canonical = CanonicalMemberBook(memberBook);
        var counts = new JsonObject();
        foreach (var pair in canonical)
        {
            counts[pair.Key] = JsonValue.Create(pair.Value!.AsArray().Count);
        }

        return counts;
    }

    public static string HashMemberBook(
        IReadOnlyDictionary<string, IEnumerable<MemberLineageRow?>> memberBook)
    {
        return Sha256Json(CanonicalMemberBook(memberBook));
    }

    public static JsonObject CaptureFinalSnapshot(
        QuoteLineage lineage,
        IReadOnlyDictionary<string, IEnumerable<MemberLineageRow?>> memberBook)
    {
        return CaptureFinalSnapshot(lineage, memberBook, "durable_save");
    }

    public static JsonObject CaptureFinalSnapshot(
        QuoteLineage lineage,
        IReadOnlyDictionary<string, IEnumerable<MemberLineageRow?>> memberBook,
        object? captureReason)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        ArgumentNullException.ThrowIfNull(memberBook);
        if (lineage.FinalSnapshot is not null)
        {
            throw new InvalidOperationException(
                "Final Member Data has already been captured for this quote lineage.");
        }

        var canonicalBook = CanonicalMemberBook(memberBook);
        var sheetHashes = new JsonObject();
        var sheetRowCounts = new JsonObject();
        var totalRowCount = 0;
        foreach (var pair in canonicalBook)
        {
            sheetHashes[pair.Key] = JsonValue.Create(Sha256Json(pair.Value));
            var count = pair.Value!.AsArray().Count;
            sheetRowCounts[pair.Key] = JsonValue.Create(count);
            totalRowCount += count;
        }

        var snapshot = new JsonObject
        {
            ["quote_dataset_id"] = JsonValue.Create(lineage.QuoteDatasetId),
            ["source_dataset_id"] = JsonValue.Create(lineage.SourceDatasetId),
            ["captured_at"] = JsonValue.Create(UtcNowText()),
            ["capture_reason"] = JsonValue.Create(PythonString(captureReason)),
            ["member_book_hash"] = JsonValue.Create(Sha256Json(canonicalBook)),
            ["sheet_hashes"] = sheetHashes,
            ["sheet_row_counts"] = sheetRowCounts,
            ["total_row_count"] = JsonValue.Create(totalRowCount)
        };
        lineage.FinalSnapshot = snapshot.DeepClone();
        return snapshot;
    }

    public static bool VerifyFinalSnapshot(
        QuoteLineage lineage,
        IReadOnlyDictionary<string, IEnumerable<MemberLineageRow?>> memberBook)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        ArgumentNullException.ThrowIfNull(memberBook);
        var current = EnsureQuoteLineage(lineage);
        if (current.FinalSnapshot is not JsonObject snapshot)
        {
            return false;
        }

        if (!PythonJsonEquals(
                snapshot["quote_dataset_id"],
                JsonValue.Create(current.QuoteDatasetId))
            || !PythonJsonEquals(
                snapshot["source_dataset_id"],
                JsonValue.Create(current.SourceDatasetId)))
        {
            return false;
        }

        var canonicalBook = CanonicalMemberBook(memberBook);
        if (!PythonJsonEquals(
                snapshot["member_book_hash"],
                JsonValue.Create(Sha256Json(canonicalBook))))
        {
            return false;
        }

        var expectedSheetHashes = new JsonObject();
        var expectedRowCounts = new JsonObject();
        var totalRowCount = 0;
        foreach (var pair in canonicalBook)
        {
            expectedSheetHashes[pair.Key] = JsonValue.Create(Sha256Json(pair.Value));
            var rowCount = pair.Value!.AsArray().Count;
            expectedRowCounts[pair.Key] = JsonValue.Create(rowCount);
            totalRowCount += rowCount;
        }

        return PythonJsonEquals(snapshot["sheet_hashes"], expectedSheetHashes)
            && PythonJsonEquals(snapshot["sheet_row_counts"], expectedRowCounts)
            && PythonJsonEquals(
                snapshot["total_row_count"],
                JsonValue.Create(totalRowCount));
    }

    private static JsonObject NewEvent(QuoteLineage lineage) =>
        new()
        {
            ["event_id"] = JsonValue.Create(NewEventId()),
            ["schema_version"] = JsonValue.Create(LineageSchemaVersion),
            ["quote_dataset_id"] = JsonValue.Create(lineage.QuoteDatasetId),
            ["source_dataset_id"] = JsonValue.Create(lineage.SourceDatasetId)
        };

    private static JsonObject AppendEvent(QuoteLineage lineage, JsonObject item)
    {
        lineage.Changes.Add(item);
        return (JsonObject)item.DeepClone();
    }

    private static (string RowId, string Field, string Sheet) CellIdentity(
        string? memberRowId,
        string? fieldName,
        string? sheetName,
        string rowIdError,
        string fieldError,
        string sheetError)
    {
        var rowId = (memberRowId ?? string.Empty).Trim();
        var field = (fieldName ?? string.Empty).Trim();
        var sheet = (sheetName ?? string.Empty).Trim();
        if (rowId.Length == 0)
        {
            throw new ArgumentException(rowIdError, paramName: null);
        }

        if (field.Length == 0)
        {
            throw new ArgumentException(fieldError, paramName: null);
        }

        if (sheet.Length == 0)
        {
            throw new ArgumentException(sheetError, paramName: null);
        }

        return (rowId, field, sheet);
    }

    private static bool EventEnvelopeIsValid(
        JsonObject item,
        JsonNode? quoteDatasetId,
        JsonNode? sourceDatasetId,
        HashSet<string> seen)
    {
        if (!new[] // standards-allow: HARDCODED_LIST -- required keys of the lineage change-event data contract
            {
                "event_id", "quote_dataset_id", "source_dataset_id",
                "operation", "changed_at", "metadata"
            }.All(item.ContainsKey))
        {
            return false;
        }

        var eventId = Stripped(item["event_id"]);
        if (eventId.Length == 0 || !seen.Add(eventId))
        {
            return false;
        }

        if (!PythonJsonEquals(item["quote_dataset_id"], quoteDatasetId)
            || !PythonJsonEquals(item["source_dataset_id"], sourceDatasetId))
        {
            return false;
        }

        var operation = GetString(item["operation"]);
        return operation is OperationCellChange
            or OperationSuggestionDecision
            or OperationRowAdded
            or OperationRowRemoved
            or OperationDuplicateRowRemoved
            or OperationSheetCleared
            or OperationSheetImported
            or OperationSheetDerived
            or OperationMemberBookCopied
            && item["metadata"] is JsonObject;
    }

    private static bool SheetAffectedRowsAreValid(JsonObject metadata)
    {
        if (!metadata.TryGetPropertyValue("affected_member_row_ids", out var affectedNode))
        {
            return true;
        }

        if (affectedNode is not JsonArray affectedRows)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rowId in affectedRows)
        {
            if (Stripped(rowId).Length == 0
                || !TryPythonSetKey(rowId, out var key)
                || !seen.Add(key))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryPythonSetKey(JsonNode? value, out string key)
    {
        if (value is null)
        {
            key = "number:0";
            return true;
        }

        if (value is JsonArray or JsonObject)
        {
            key = string.Empty;
            return false;
        }

        var jsonValue = (JsonValue)value;
        if (jsonValue.TryGetValue<string>(out var text))
        {
            key = $"string:{text}";
            return true;
        }

        if (jsonValue.TryGetValue<bool>(out var boolean))
        {
            key = boolean ? "number:1" : "number:0";
            return true;
        }

        if (TryGetNumber(jsonValue, out var number))
        {
            key = $"number:{number.ToString("R", CultureInfo.InvariantCulture)}";
            return true;
        }

        key = $"other:{jsonValue.ToJsonString()}";
        return true;
    }

    private static bool IsNullOrEmptyString(JsonNode? value)
    {
        return value is null
            || value is JsonValue jsonValue
            && jsonValue.TryGetValue<string>(out var text)
            && text.Length == 0;
    }

    private static string Stripped(JsonNode? value)
    {
        if (value is null)
        {
            return string.Empty;
        }

        if (value is JsonArray { Count: 0 } || value is JsonObject { Count: 0 })
        {
            return string.Empty;
        }

        if (value is JsonValue jsonValue)
        {
            if (jsonValue.TryGetValue<string>(out var text))
            {
                return text.Trim();
            }

            if (jsonValue.TryGetValue<bool>(out var boolean) && !boolean)
            {
                return string.Empty;
            }

            if (TryGetNumber(jsonValue, out var number) && number == 0d)
            {
                return string.Empty;
            }
        }

        return PythonString(value).Trim();
    }

    private static string? GetString(JsonNode? value)
    {
        return value is JsonValue jsonValue
            && jsonValue.TryGetValue<string>(out var text)
                ? text
                : null;
    }

    private static JsonNode? NormalizeEventValue(JsonNode? value) =>
        CanonicalValue(value);

    private static bool CanonicalJsonEquals(JsonNode? left, JsonNode? right) =>
        PythonJsonEquals(left, right);

    private static bool PythonJsonEquals(JsonNode? left, JsonNode? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        if (left is JsonArray leftArray && right is JsonArray rightArray)
        {
            if (leftArray.Count != rightArray.Count)
            {
                return false;
            }

            for (var index = 0; index < leftArray.Count; index++)
            {
                if (!PythonJsonEquals(leftArray[index], rightArray[index]))
                {
                    return false;
                }
            }

            return true;
        }

        if (left is JsonObject leftObject && right is JsonObject rightObject)
        {
            if (leftObject.Count != rightObject.Count)
            {
                return false;
            }

            foreach (var pair in leftObject)
            {
                if (!rightObject.TryGetPropertyValue(pair.Key, out var propertyValue)
                    || !PythonJsonEquals(pair.Value, propertyValue))
                {
                    return false;
                }
            }

            return true;
        }

        if (left is not JsonValue leftValue || right is not JsonValue rightValue)
        {
            return false;
        }

        var leftIsBoolean = leftValue.TryGetValue<bool>(out var leftBoolean);
        var rightIsBoolean = rightValue.TryGetValue<bool>(out var rightBoolean);
        var leftIsNumber = TryGetNumber(leftValue, out var leftNumber);
        var rightIsNumber = TryGetNumber(rightValue, out var rightNumber);
        if ((leftIsBoolean || leftIsNumber) && (rightIsBoolean || rightIsNumber))
        {
            var comparableLeft = leftIsBoolean ? leftBoolean ? 1d : 0d : leftNumber;
            var comparableRight = rightIsBoolean ? rightBoolean ? 1d : 0d : rightNumber;
            return comparableLeft == comparableRight;
        }

        return leftValue.TryGetValue<string>(out var leftText)
            && rightValue.TryGetValue<string>(out var rightText)
            && string.Equals(leftText, rightText, StringComparison.Ordinal);
    }

    private static bool TryGetNumber(JsonValue value, out double number)
    {
        if (value.TryGetValue<double>(out number))
        {
            return true;
        }

        if (value.TryGetValue<float>(out var single))
        {
            number = single;
            return true;
        }

        if (value.TryGetValue<decimal>(out var decimalNumber))
        {
            number = (double)decimalNumber;
            return true;
        }

        if (value.TryGetValue<int>(out var integer))
        {
            number = integer;
            return true;
        }

        if (value.TryGetValue<long>(out var longInteger))
        {
            number = longInteger;
            return true;
        }

        if (value.TryGetValue<JsonElement>(out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetDouble(out number))
        {
            return true;
        }

        number = 0;
        return false;
    }

    private static JsonNode? OptionalString(object? value) =>
        value is null ? null : JsonValue.Create(PythonString(value));

    private static JsonNode? OptionalFloat(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is bool boolean)
        {
            return JsonValue.Create(boolean ? 1d : 0d);
        }

        if (value is JsonValue jsonValue)
        {
            if (jsonValue.TryGetValue<string>(out var text))
            {
                return JsonValue.Create(ParsePythonFloat(text));
            }

            if (jsonValue.TryGetValue<bool>(out var jsonBoolean))
            {
                return JsonValue.Create(jsonBoolean ? 1d : 0d);
            }

            if (TryGetNumber(jsonValue, out var jsonNumber))
            {
                return JsonValue.Create(jsonNumber);
            }
        }

        if (value is string stringValue)
        {
            return JsonValue.Create(ParsePythonFloat(stringValue));
        }

        if (value is double doubleValue)
        {
            return JsonValue.Create(doubleValue);
        }

        if (value is float floatValue)
        {
            return JsonValue.Create((double)floatValue);
        }

        if (value is IConvertible convertible)
        {
            try
            {
                return JsonValue.Create(convertible.ToDouble(CultureInfo.InvariantCulture));
            }
            catch (FormatException)
            {
                throw new ArgumentException(
                    $"float() argument must be a string or a real number, not '{value.GetType().Name}'",
                    paramName: null);
            }
        }

        throw new ArgumentException(
            $"float() argument must be a string or a real number, not '{value.GetType().Name}'",
            paramName: null);
    }

    private static double ParsePythonFloat(string value)
    {
        try
        {
            return double.Parse(
                value,
                NumberStyles.Float | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            throw new ArgumentException(
                $"could not convert string to float: {PythonRepr(value)}",
                paramName: null);
        }
    }

    private static string PythonString(object? value) =>
        value switch
        {
            null => "None",
            string text => text,
            bool boolean => boolean ? "True" : "False",
            double number => PythonFloatText(number),
            float number => PythonFloatText(number),
            JsonValue jsonValue when jsonValue.TryGetValue<string>(out var text) => text,
            JsonValue jsonValue when jsonValue.TryGetValue<bool>(out var boolean) =>
                boolean ? "True" : "False",
            JsonValue jsonValue when jsonValue.TryGetValue<double>(out var number) =>
                PythonFloatText(number),
            IFormattable formattable =>
                formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty,
            _ => value.ToString() ?? string.Empty
        };

    private static string PythonStrippedOrEmpty(object? value)
    {
        if (value is null
            || value is string empty && empty.Length == 0
            || value is JsonArray { Count: 0 }
            || value is JsonObject { Count: 0 }
            || value is ICollection collection && collection.Count == 0)
        {
            return string.Empty;
        }

        if (value is bool boolean && !boolean)
        {
            return string.Empty;
        }

        if (value is int integer && integer == 0
            || value is long longInteger && longInteger == 0
            || value is double number && number == 0d
            || value is decimal decimalNumber && decimalNumber == 0m)
        {
            return string.Empty;
        }

        return PythonString(value).Trim();
    }

    private static List<string> UniqueRowIds(IEnumerable<string>? values)
    {
        var ids = new List<string>();
        foreach (var value in values ?? [])
        {
            var id = value?.Trim() ?? string.Empty;
            if (id.Length > 0 && !ids.Contains(id, StringComparer.Ordinal))
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    private static readonly HashSet<string> StructuralOperations =
        new(StringComparer.Ordinal)
        {
            OperationRowAdded,
            OperationRowRemoved,
            OperationDuplicateRowRemoved,
            OperationSheetCleared,
            OperationSheetImported,
            OperationSheetDerived,
            OperationMemberBookCopied
        };

    private static string Sha256Json(JsonNode? payload)
    {
        var encoded = Encoding.UTF8.GetBytes(WriteCanonicalJson(CanonicalValue(payload)));
        return Convert.ToHexString(SHA256.HashData(encoded)).ToLowerInvariant();
    }

    private static string WriteCanonicalJson(JsonNode? node)
    {
        if (node is null)
        {
            return "null";
        }

        if (node is JsonObject jsonObject)
        {
            return "{" + string.Join(
                ",",
                jsonObject.OrderBy(pair => pair.Key, PythonUnicodeComparer)
                    .Select(pair => $"{JsonSerializer.Serialize(pair.Key, JsonOptions)}:{WriteCanonicalJson(pair.Value)}")) + "}";
        }

        if (node is JsonArray jsonArray)
        {
            return "[" + string.Join(",", jsonArray.Select(WriteCanonicalJson)) + "]";
        }

        if (node is JsonValue jsonValue)
        {
            if (jsonValue.TryGetValue<string>(out var text))
            {
                return JsonSerializer.Serialize(text, JsonOptions);
            }

            if (jsonValue.TryGetValue<bool>(out var boolean))
            {
                return boolean ? "true" : "false";
            }

            if (jsonValue.TryGetValue<int>(out var integer))
            {
                return integer.ToString(CultureInfo.InvariantCulture);
            }

            if (jsonValue.TryGetValue<long>(out var longInteger))
            {
                return longInteger.ToString(CultureInfo.InvariantCulture);
            }

            if (jsonValue.TryGetValue<decimal>(out var decimalNumber))
            {
                return decimalNumber.ToString(CultureInfo.InvariantCulture);
            }

            if (jsonValue.TryGetValue<double>(out var number))
            {
                if (double.IsNaN(number) || double.IsInfinity(number))
                {
                    throw new ArgumentException("Out of range float values are not JSON compliant", paramName: null);
                }

                return PythonFloatText(number);
            }

            if (jsonValue.TryGetValue<float>(out var single))
            {
                if (float.IsNaN(single) || float.IsInfinity(single))
                {
                    throw new ArgumentException("Out of range float values are not JSON compliant", paramName: null);
                }

                return PythonFloatText(single);
            }

            if (jsonValue.TryGetValue<JsonElement>(out var element))
            {
                return element.GetRawText();
            }

            return JsonSerializer.Serialize(jsonValue.ToString(), JsonOptions);
        }

        throw new ArgumentException("Unsupported canonical JSON value.", paramName: null);
    }

    private static string PythonFloatText(double value)
    {
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        if (text.Contains('E', StringComparison.Ordinal))
        {
            text = text.Replace("E", "e", StringComparison.Ordinal);
            return text;
        }

        return text.Contains('.', StringComparison.Ordinal) ? text : text + ".0";
    }

    private static int ComparePythonUnicode(string left, string right)
    {
        var leftIndex = 0;
        var rightIndex = 0;
        while (leftIndex < left.Length && rightIndex < right.Length)
        {
            var comparison = ReadUnicodeCodePoint(left, ref leftIndex)
                .CompareTo(ReadUnicodeCodePoint(right, ref rightIndex));
            if (comparison != 0)
            {
                return comparison;
            }
        }

        return (left.Length - leftIndex).CompareTo(right.Length - rightIndex);
    }

    private static int ReadUnicodeCodePoint(string value, ref int index)
    {
        var first = value[index++];
        if (char.IsHighSurrogate(first) &&
            index < value.Length &&
            char.IsLowSurrogate(value[index]))
        {
            return char.ConvertToUtf32(first, value[index++]);
        }

        return first;
    }

    private static bool IsValidRowOrigin(string? rowOrigin)
    {
        return rowOrigin is RowOriginCsvImport
            or RowOriginClipboardPaste
            or RowOriginManualEntry
            or RowOriginQuoteCopy
            or RowOriginMasterDerived
            or RowOriginLegacyBaseline;
    }

    private static long ToSourceRowNumber(object sourceRowNumber)
    {
        return sourceRowNumber switch
        {
            int value => value,
            byte value => value,
            sbyte value => value,
            short value => value,
            ushort value => value,
            uint value => value,
            long value => value,
            float value => checked((long)MathF.Truncate(value)),
            double value => checked((long)Math.Truncate(value)),
            decimal value => checked((long)decimal.Truncate(value)),
            string value => ParseSourceRowNumber(value),
            _ => throw new ArgumentException("source_row_number must be an integer or None", paramName: null)
        };
    }

    private static long ParseSourceRowNumber(string value)
    {
        try
        {
            if (value.Contains('_'))
            {
                for (var index = 0; index < value.Length; index++)
                {
                    if (value[index] == '_' &&
                        (index == 0 ||
                         index == value.Length - 1 ||
                         value[index - 1] is < '0' or > '9' ||
                         value[index + 1] is < '0' or > '9'))
                    {
                        throw new FormatException();
                    }
                }

                value = value.Replace("_", string.Empty, StringComparison.Ordinal);
            }

            return long.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            throw new ArgumentException(
                $"invalid literal for int() with base 10: {PythonRepr(value)}",
                paramName: null);
        }
    }

    private static string PythonRepr(string? value)
    {
        if (value is null)
        {
            return "None";
        }

        var quote = value.Contains('\'') && !value.Contains('"') ? '"' : '\'';
        var escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(quote.ToString(), $"\\{quote}", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal);
        return $"{quote}{escaped}{quote}";
    }

    private static string PythonRepr(object? value)
    {
        return value switch
        {
            null => "None",
            string text => PythonRepr(text),
            bool boolean => boolean ? "True" : "False",
            double number => PythonFloatText(number),
            float number => PythonFloatText(number),
            _ => PythonString(value)
        };
    }
}
