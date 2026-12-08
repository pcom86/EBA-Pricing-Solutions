#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Members;

public sealed class MemberSheetEditor(AppState state)
{
    private const string ClipboardSource = "clipboard_paste";
    private const string CellCleared = "cell_cleared";

    public IReadOnlyList<string> Sheets => MemberData.AllSheets;

    public IReadOnlyList<MemberSheetColumn> Columns(string sheet)
    {
        ValidateSheet(sheet);
        return MemberData.ColumnsFor(sheet);
    }

    public IReadOnlyList<MemberRow> Rows(string sheet)
    {
        ValidateSheet(sheet);
        return state.ActiveQuote.Members.GetSheetRows(sheet);
    }

    public string Display(MemberRow row, MemberSheetColumn column) =>
        MemberSheetCells.Display(row, column);

    public void AddRow(string sheet)
    {
        var rows = Rows(sheet).ToList();
        rows.Add(new MemberRow());
        state.ActiveQuote.Members.SetSheetRows(sheet, rows);
    }

    public void Edit(string sheet, int rowIndex, int columnIndex, string text)
    {
        var columns = Columns(sheet);
        var rows = Rows(sheet).ToList();
        if (rowIndex < 0 || rowIndex >= rows.Count || columnIndex < 0 || columnIndex >= columns.Count)
            throw new InvalidOperationException("The selected member cell is no longer available.");
        var column = columns[columnIndex];
        if (!MemberSheetCells.IsEditable(column))
            throw new InvalidOperationException("The selected member cell is read-only.");
        var value = MemberSheetCells.Parse(column, text);
        ApplyRow(sheet, rows[rowIndex], [(column.Field!, value)],
            MemberLineage.RowOriginManualEntry, MemberLineage.ChangeSourceManualEdit);
        state.ActiveQuote.Members.SetSheetRows(sheet, rows);
    }

    public void Paste(string sheet, int top, int left, string text)
    {
        var columns = Columns(sheet);
        var rows = Rows(sheet).ToList();
        if (top < 0 || top >= rows.Count || left < 0 || left >= columns.Count)
            throw new InvalidOperationException("The selected member cell is no longer available.");
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n').Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        if (lines.Count == 0) return;
        var parsed = lines.Select(line => ParseLine(columns, left, line)).ToArray();
        while (rows.Count < top + parsed.Length) rows.Add(new MemberRow());
        for (var index = 0; index < parsed.Length; index++)
            ApplyRow(sheet, rows[top + index], parsed[index],
                MemberLineage.RowOriginClipboardPaste, ClipboardSource);
        state.ActiveQuote.Members.SetSheetRows(sheet, rows);
    }

    public void RemoveRow(string sheet, int rowIndex)
    {
        var rows = Rows(sheet).ToList();
        if (rowIndex < 0 || rowIndex >= rows.Count)
            throw new InvalidOperationException("The selected member row is no longer available.");
        var row = rows[rowIndex];
        if (!row.IsBlank() || !string.IsNullOrWhiteSpace(row.MemberRowId))
        {
            MemberLineage.EnsureMemberIdentity(new MemberRowIdentity(row), MemberLineage.RowOriginLegacyBaseline);
            var lineage = EnsureLineage(state.ActiveQuote.Members);
            MemberLineage.AppendStructuralEvent(lineage, MemberLineage.OperationRowRemoved,
                sheetName: sheet, memberRowId: row.MemberRowId, rowOrigin: row.RowOrigin,
                metadata: new JsonObject { ["reason"] = "explicit_row_delete" });
        }
        rows.RemoveAt(rowIndex);
        state.ActiveQuote.Members.SetSheetRows(sheet, rows);
    }

    private static List<(string Field, JsonNode? Value)> ParseLine(
        IReadOnlyList<MemberSheetColumn> columns, int left, string line)
    {
        var cells = line.Split('\t');
        var result = new List<(string, JsonNode?)>();
        for (var index = 0; index < cells.Length && left + index < columns.Count; index++)
        {
            var column = columns[left + index];
            if (MemberSheetCells.IsEditable(column))
                result.Add((column.Field!, MemberSheetCells.Parse(column, cells[index])));
        }
        return result;
    }

    private void ApplyRow(string sheet, MemberRow row,
        IReadOnlyList<(string Field, JsonNode? Value)> edits, string origin, string source)
    {
        var hadIdentity = !string.IsNullOrWhiteSpace(row.MemberRowId);
        var hadContent = Columns(sheet).Where(MemberSheetCells.IsEditable)
            .Any(column => !IsEmpty(MemberSheetCells.Read(row, column.Field!)));
        var changes = new List<(string Field, JsonNode? Before, JsonNode? After)>();
        foreach (var (field, value) in edits)
        {
            var before = MemberSheetCells.Read(row, field);
            MemberSheetCells.Write(row, field, value);
            var after = MemberSheetCells.Read(row, field);
            if (!JsonNode.DeepEquals(before, after)) changes.Add((field, before, after));
        }
        if (changes.Count == 0) return;
        if (!hadIdentity && row.IsBlank())
        {
            row.MemberRowId = MemberLineage.NewMemberRowId();
            row.RowOrigin = hadContent ? MemberLineage.RowOriginLegacyBaseline : origin;
        }
        else
            MemberLineage.EnsureMemberIdentity(new MemberRowIdentity(row),
                hadContent ? MemberLineage.RowOriginLegacyBaseline : origin);
        if (string.IsNullOrWhiteSpace(row.MemberRowId)) return;
        var lineage = EnsureLineage(state.ActiveQuote.Members);
        if (!hadIdentity && !hadContent)
            MemberLineage.AppendStructuralEvent(lineage, MemberLineage.OperationRowAdded,
                sheetName: sheet, memberRowId: row.MemberRowId, rowOrigin: row.RowOrigin);
        foreach (var (field, before, after) in changes)
            MemberLineage.AppendChangeEvent(lineage, sheet, row.MemberRowId, field, before, after,
                new MemberChangeEventOptions { ChangeSource = source, Decision = Decision(before, after) });
    }

    private static string Decision(JsonNode? before, JsonNode? after) =>
        IsEmpty(after) && !IsEmpty(before) ? CellCleared : MemberLineage.DecisionManualChange;

    private static bool IsEmpty(JsonNode? value) =>
        value is null || value is JsonValue json && json.TryGetValue<string>(out var text) && text == "";

    private static QuoteLineage EnsureLineage(MemberCensus members) =>
        members.Lineage = MemberLineage.EnsureQuoteLineage(members.Lineage);

    private static void ValidateSheet(string sheet)
    {
        if (!MemberData.AllSheets.Contains(sheet, StringComparer.Ordinal))
            throw new InvalidOperationException("The selected member sheet is not available.");
    }
}
