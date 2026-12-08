#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Core;

public static class MemberLineageReplay
{
    public static IReadOnlyList<MemberRow> Substantive(IEnumerable<MemberRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return rows.Where(row => !row.IsBlank()).ToArray();
    }

    public static IReadOnlyList<MemberRow> InitialMemberRows(Quote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (quote.Members.Lineage is not { } lineage)
        {
            return Array.Empty<MemberRow>();
        }

        var initialRows = MemberLineage.InitialSnapshotRows(lineage);
        var rows = new List<MemberRow>(initialRows.Count);
        foreach (var node in initialRows)
        {
            if (node is not JsonObject record)
            {
                throw new JsonException("Initial MemberRow record must be a JSON object.");
            }

            rows.Add(ReadMemberRow(record));
        }

        return rows;
    }

    public static MemberReplayResult ReplayMaster(Quote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var initial = InitialMemberRows(quote);
        if (initial.Count == 0)
        {
            return new MemberReplayResult(
                MemberReplayStatus.NoInitial,
                Array.Empty<MemberRow>(),
                Array.Empty<string?>(),
                Array.Empty<string?>(),
                Array.Empty<string?>(),
                ["No Initial master snapshot is available."]);
        }

        var rows = initial.ToList();
        var applied = new List<string?>();
        var ignored = new List<string?>();
        var boundaries = new List<string?>();
        var notes = new List<string>();
        var events = quote.Members.Lineage?.Changes
            .Select(change => (JsonObject)change.DeepClone())
            .ToArray() ?? [];

        foreach (var item in events)
        {
            var eventId = EventId(item);
            var operation = GetString(item["operation"]);
            var sheetName = GetString(item["sheet_name"]);

            if (!string.IsNullOrEmpty(sheetName) && sheetName != MemberData.MasterSheet)
            {
                ignored.Add(eventId);
                continue;
            }

            if (operation == MemberLineage.OperationMemberBookCopied)
            {
                boundaries.Add(eventId);
                notes.Add(
                    "member_book_copied cannot be reconstructed from the sparse event alone because the complete source member book is not embedded in that event.");
                continue;
            }

            if (operation == MemberLineage.OperationSheetImported
                && sheetName == MemberData.MasterSheet)
            {
                boundaries.Add(eventId);
                notes.Add(
                    "master sheet_imported cannot be reconstructed from the structural event alone because the replacement dataset is not embedded in that event.");
                continue;
            }

            if (operation == MemberLineage.OperationSheetDerived)
            {
                ignored.Add(eventId);
                continue;
            }

            if (operation == MemberLineage.OperationCellChange)
            {
                ApplyCellValue(
                    rows,
                    RequiredEventString(item, "member_row_id"),
                    RequiredEventString(item, "field_name"),
                    item["final_value"]);
                applied.Add(eventId);
                continue;
            }

            if (operation == MemberLineage.OperationSuggestionDecision)
            {
                var decision = GetString(item["decision"]);
                if (decision == MemberLineage.DecisionRejected)
                {
                    applied.Add(eventId);
                    continue;
                }

                if (decision is MemberLineage.DecisionAccepted or MemberLineage.DecisionEdited)
                {
                    ApplyCellValue(
                        rows,
                        RequiredEventString(item, "member_row_id"),
                        RequiredEventString(item, "field_name"),
                        item["final_value"]);
                    applied.Add(eventId);
                    continue;
                }

                throw new ArgumentException(
                    $"Unsupported suggestion decision during replay: {PythonRepr(item["decision"])}",
                    paramName: null);
            }

            if (operation == MemberLineage.OperationRowAdded)
            {
                var rowId = PythonOrEmpty(item["member_row_id"]);
                if (rowId.Length == 0)
                {
                    throw new ArgumentException("row_added event has no member_row_id.", paramName: null);
                }

                if (RowPosition(rows, rowId) is null)
                {
                    var metadata = item["metadata"] as JsonObject;
                    rows.Add(new MemberRow
                    {
                        MemberRowId = rowId,
                        RowOrigin = PythonOrEmpty(metadata?["row_origin"])
                    });
                }

                applied.Add(eventId);
                continue;
            }

            if (operation is MemberLineage.OperationRowRemoved or MemberLineage.OperationDuplicateRowRemoved)
            {
                var rowId = PythonOrEmpty(item["member_row_id"]);
                if (!RemoveRow(rows, rowId))
                {
                    throw new ArgumentException(
                        $"{operation} references a row not present in the reconstruction.",
                        paramName: null);
                }

                applied.Add(eventId);
                continue;
            }

            if (operation == MemberLineage.OperationSheetCleared)
            {
                rows = [];
                applied.Add(eventId);
                continue;
            }

            throw new ArgumentException(
                $"Unsupported lineage operation during master replay: {PythonRepr(item["operation"])}",
                paramName: null);
        }

        return new MemberReplayResult(
            boundaries.Count > 0 ? MemberReplayStatus.Boundary : MemberReplayStatus.VerifiedCandidate,
            rows,
            applied,
            ignored,
            boundaries,
            notes);
    }

    public static MemberReplayComparisonResult CompareReplayedMasterToCurrent(Quote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var replay = ReplayMaster(quote);
        var currentRows = Substantive(quote.Members.GetSheetRows(MemberData.MasterSheet));
        if (replay.Status == MemberReplayStatus.NoInitial)
        {
            return new MemberReplayComparisonResult(
                replay,
                MemberReplayComparisonStatus.NoInitial,
                null,
                null,
                null,
                0,
                currentRows.Count);
        }

        var replayRows = ToLineageRows(Substantive(replay.Rows));
        var currentLineageRows = ToLineageRows(currentRows);
        var replayCanonical = MemberLineage.CanonicalMemberRows(replayRows);
        var currentCanonical = MemberLineage.CanonicalMemberRows(currentLineageRows);
        var matches = replayCanonical.SequenceEqual(currentCanonical);
        var status = replay.Status == MemberReplayStatus.Boundary
            ? MemberReplayComparisonStatus.Boundary
            : matches
                ? MemberReplayComparisonStatus.Verified
                : MemberReplayComparisonStatus.Mismatch;

        return new MemberReplayComparisonResult(
            replay,
            status,
            matches,
            MemberLineage.HashMemberRows(replayRows),
            MemberLineage.HashMemberRows(currentLineageRows),
            replay.Rows.Count,
            currentRows.Count);
    }

    public static Dictionary<string, MemberRow> Index(IEnumerable<MemberRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var index = new Dictionary<string, MemberRow>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var rowId = MemberText.PythonStrip(row.MemberRowId);
            if (rowId.Length == 0)
            {
                throw new ArgumentException(
                    "Reconstruction encountered a substantive row without member_row_id.",
                    paramName: null);
            }

            if (!index.TryAdd(rowId, row))
            {
                throw new ArgumentException(
                    $"Reconstruction encountered duplicate member_row_id {PythonRepr(rowId)}.",
                    paramName: null);
            }
        }

        return index;
    }

    public static int? RowPosition(IReadOnlyList<MemberRow> rows, string memberRowId)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(memberRowId);
        for (var index = 0; index < rows.Count; index++)
        {
            if (string.Equals(rows[index].MemberRowId, memberRowId, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return null;
    }

    public static bool RemoveRow(IList<MemberRow> rows, string memberRowId)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(memberRowId);
        var position = RowPosition(rows as IReadOnlyList<MemberRow> ?? rows.ToArray(), memberRowId);
        if (position is null)
        {
            return false;
        }

        rows.RemoveAt(position.Value);
        return true;
    }

    public static void ApplyCellValue(
        IList<MemberRow> rows,
        string memberRowId,
        string fieldName,
        JsonNode? value)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(memberRowId);
        ArgumentNullException.ThrowIfNull(fieldName);

        var rowIndex = Index(rows);
        if (!rowIndex.TryGetValue(memberRowId, out var row))
        {
            throw new ArgumentException(
                $"Cell event references unknown member_row_id {PythonRepr(memberRowId)}.",
                paramName: null);
        }

        switch (fieldName)
        {
            case "name":
                row.Name = ReadString(value, fieldName);
                break;
            case "member_id":
                row.MemberId = ReadString(value, fieldName);
                break;
            case "gender":
                row.Gender = ReadString(value, fieldName);
                break;
            case "dob":
                row.Dob = ReadString(value, fieldName);
                break;
            case "salary":
                row.Salary = ReadNullableValue<double>(value, fieldName);
                break;
            case "status":
                row.Status = ReadString(value, fieldName);
                break;
            case "date_of_disability":
                row.DateOfDisability = ReadString(value, fieldName);
                break;
            case "gla_cat":
                row.GlaCat = ReadNullableValue<int>(value, fieldName);
                break;
            case "fc_cat":
                row.FcCat = ReadNullableValue<int>(value, fieldName);
                break;
            case "gip_cat":
                row.GipCat = ReadNullableValue<int>(value, fieldName);
                break;
            case "tip_cat":
                row.TipCat = ReadNullableValue<int>(value, fieldName);
                break;
            case "marital_status":
                row.MaritalStatus = ReadString(value, fieldName);
                break;
            case "dob_flag":
                row.DobFlag = ReadString(value, fieldName);
                break;
            case "sal_flag":
                row.SalFlag = ReadString(value, fieldName);
                break;
            case "master_flag":
                row.MasterFlag = ReadString(value, fieldName);
                break;
            case "comment":
                row.Comment = ReadString(value, fieldName);
                break;
            case "member_row_id":
                row.MemberRowId = ReadString(value, fieldName);
                break;
            case "source_row_number":
                row.SourceRowNumber = ReadNullableValue<int>(value, fieldName);
                break;
            case "row_origin":
                row.RowOrigin = ReadString(value, fieldName);
                break;
            case "parent_member_row_id":
                row.ParentMemberRowId = ReadString(value, fieldName);
                break;
            case "category_flag":
                row.CategoryFlag = ReadNullableValue<int>(value, fieldName);
                break;
            case "nra":
                row.Nra = ReadNullableValue<decimal>(value, fieldName);
                break;
            case "hcc_waiver":
                row.HccWaiver = ReadString(value, fieldName);
                break;
            case "waiver_pct":
                row.WaiverPct = ReadNullableValue<double>(value, fieldName);
                break;
            case "computed":
                row.Computed = value is JsonObject computed
                    ? (JsonObject)computed.DeepClone()
                    : throw new JsonException("MemberRow field 'computed' must be a JSON object.");
                break;
            default:
                throw new ArgumentException(
                    $"Cell event references unknown MemberRow field {PythonRepr(fieldName)}.",
                    paramName: null);
        }
    }

    private static MemberRow ReadMemberRow(JsonObject record)
    {
        var sourceRowNumber = ReadNullableValue<long>(record["source_row_number"], "source_row_number");
        return new MemberRow
        {
            Name = ReadString(record["name"], "name"),
            MemberId = ReadString(record["member_id"], "member_id"),
            Gender = ReadString(record["gender"], "gender"),
            Dob = ReadString(record["dob"], "dob"),
            Salary = ReadNullableValue<double>(record["salary"], "salary"),
            Status = ReadString(record["status"], "status"),
            DateOfDisability = ReadString(record["date_of_disability"], "date_of_disability"),
            GlaCat = ReadNullableValue<int>(record["gla_cat"], "gla_cat"),
            FcCat = ReadNullableValue<int>(record["fc_cat"], "fc_cat"),
            GipCat = ReadNullableValue<int>(record["gip_cat"], "gip_cat"),
            TipCat = ReadNullableValue<int>(record["tip_cat"], "tip_cat"),
            MaritalStatus = ReadString(record["marital_status"], "marital_status"),
            DobFlag = ReadString(record["dob_flag"], "dob_flag"),
            SalFlag = ReadString(record["sal_flag"], "sal_flag"),
            MasterFlag = ReadString(record["master_flag"], "master_flag"),
            Comment = ReadString(record["comment"], "comment"),
            MemberRowId = ReadString(record["member_row_id"], "member_row_id"),
            SourceRowNumber = sourceRowNumber is null ? null : checked((int)sourceRowNumber.Value),
            RowOrigin = ReadString(record["row_origin"], "row_origin"),
            ParentMemberRowId = ReadString(record["parent_member_row_id"], "parent_member_row_id"),
            CategoryFlag = ReadNullableValue<int>(record["category_flag"], "category_flag"),
            Nra = ReadNullableValue<decimal>(record["nra"], "nra"),
            HccWaiver = ReadString(record["hcc_waiver"], "hcc_waiver"),
            WaiverPct = ReadNullableValue<double>(record["waiver_pct"], "waiver_pct"),
            Computed = record["computed"] is JsonObject computed
                ? (JsonObject)computed.DeepClone()
                : []
        };
    }

    private static string ReadString(JsonNode? value, string fieldName)
    {
        if (value is null)
        {
            return string.Empty;
        }

        if (value is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text))
        {
            return text;
        }

        throw new JsonException($"MemberRow field '{fieldName}' must be a string or null.");
    }

    private static T? ReadNullableValue<T>(JsonNode? value, string fieldName)
        where T : struct
    {
        if (value is null)
        {
            return null;
        }

        if (value is JsonValue jsonValue && jsonValue.TryGetValue<T>(out var result))
        {
            return result;
        }

        throw new JsonException($"MemberRow field '{fieldName}' has an invalid value.");
    }

    private static string PythonRepr(string value)
    {
        var quote = value.Contains('\'') && !value.Contains('"') ? '"' : '\'';
        var escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(quote.ToString(), $"\\{quote}", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal);
        return $"{quote}{escaped}{quote}";
    }

    private static string PythonRepr(JsonNode? value)
    {
        if (value is null)
        {
            return "None";
        }

        if (value is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text))
        {
            return PythonRepr(text);
        }

        if (value is JsonValue booleanValue && booleanValue.TryGetValue<bool>(out var boolean))
        {
            return boolean ? "True" : "False";
        }

        return value.ToJsonString();
    }

    private static string PythonOrEmpty(JsonNode? value)
    {
        if (value is null
            || value is JsonValue stringValue && stringValue.TryGetValue<string>(out var text) && text.Length == 0
            || value is JsonValue booleanValue && booleanValue.TryGetValue<bool>(out var boolean) && !boolean
            || value is JsonValue numberValue && numberValue.TryGetValue<double>(out var number) && number == 0d
            || value is JsonArray { Count: 0 }
            || value is JsonObject { Count: 0 })
        {
            return string.Empty;
        }

        if (value is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var stringText))
        {
            return stringText;
        }

        if (value is JsonValue jsonBoolean && jsonBoolean.TryGetValue<bool>(out var booleanResult))
        {
            return booleanResult ? "True" : "False";
        }

        return value.ToString();
    }

    private static string? EventId(JsonObject item)
    {
        return item["event_id"] is JsonValue value && value.TryGetValue<string>(out var id)
            ? id
            : null;
    }

    private static string RequiredEventString(JsonObject item, string fieldName)
    {
        return item[fieldName] is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : throw new JsonException($"Lineage event field '{fieldName}' must be a string.");
    }

    private static string? GetString(JsonNode? value)
    {
        return value is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text)
            ? text
            : null;
    }

    private static IReadOnlyList<MemberLineageRow> ToLineageRows(IEnumerable<MemberRow> rows)
    {
        return rows.Select(row => new MemberLineageRow
        {
            Name = row.Name,
            MemberId = row.MemberId,
            Gender = row.Gender,
            Dob = row.Dob,
            Salary = row.Salary,
            Status = row.Status,
            DateOfDisability = row.DateOfDisability,
            GlaCat = row.GlaCat,
            FcCat = row.FcCat,
            GipCat = row.GipCat,
            TipCat = row.TipCat,
            MaritalStatus = row.MaritalStatus,
            DobFlag = row.DobFlag,
            SalFlag = row.SalFlag,
            MasterFlag = row.MasterFlag,
            Comment = row.Comment,
            MemberRowId = row.MemberRowId,
            SourceRowNumber = row.SourceRowNumber,
            RowOrigin = row.RowOrigin,
            ParentMemberRowId = row.ParentMemberRowId,
            CategoryFlag = row.CategoryFlag,
            Nra = row.Nra,
            HccWaiver = row.HccWaiver,
            WaiverPct = row.WaiverPct
        }).ToArray();
    }
}
