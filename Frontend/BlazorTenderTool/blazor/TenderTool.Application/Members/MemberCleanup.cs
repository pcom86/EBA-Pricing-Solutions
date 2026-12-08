#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Members;

public sealed class MemberCleanup(AppState state, CategoryMasterData masterData, MemberSheetEditor editor)
{
    public (IReadOnlyDictionary<MemberSuggestionKey, MemberSuggestion> Suggestions,
        IReadOnlyList<DuplicateGroup> Duplicates) Preview(string sheet)
    {
        var rows = editor.Rows(sheet);
        return (MemberData.SuggestFixes(rows, state.Scheme.Details.CalculationDate, masterData),
            MemberData.FindDuplicateGroups(rows));
    }

    public void Apply(string sheet, IReadOnlyDictionary<MemberSuggestionKey, MemberSuggestion> preview,
        IReadOnlyCollection<MemberSuggestionKey> accepted, IReadOnlyCollection<int> deleted)
    {
        var current = Preview(sheet);
        if (preview.Count != current.Suggestions.Count
            || preview.Any(item => !current.Suggestions.TryGetValue(item.Key, out var value) || value != item.Value)
            || accepted.Any(key => !preview.ContainsKey(key))
            || deleted.Any(index => !current.Duplicates.Any(group => group.Rows.Contains(index))))
            throw new InvalidOperationException("Cleanup suggestions changed. Reopen cleanup and review them again.");

        var rows = editor.Rows(sheet).ToList();
        foreach (var (key, suggestion) in preview.Where(item => accepted.Contains(item.Key)))
            ApplySuggestion(sheet, rows[key.RowIndex], key, suggestion, true);
        foreach (var (key, suggestion) in preview.Where(item => !accepted.Contains(item.Key)))
            ApplySuggestion(sheet, rows[key.RowIndex], key, suggestion, false);
        foreach (var index in deleted.Distinct().OrderDescending())
            RemoveDuplicate(sheet, rows, index);
        state.ActiveQuote.Members.SetSheetRows(sheet, rows);
    }

    public void Clear(string sheet)
    {
        var rows = editor.Rows(sheet);
        var ids = rows.Where(row => !row.IsBlank() || !string.IsNullOrWhiteSpace(row.MemberRowId))
            .Select(EnsureIdentity).ToArray();
        if (ids.Length > 0)
            MemberLineage.AppendStructuralEvent(Lineage(), MemberLineage.OperationSheetCleared,
                sheetName: sheet, affectedMemberRowIds: ids,
                metadata: new JsonObject { ["removed_row_count"] = ids.Length });
        state.ActiveQuote.Members.SetSheetRows(sheet, []);
    }

    private void ApplySuggestion(string sheet, MemberRow row, MemberSuggestionKey key,
        MemberSuggestion suggestion, bool accepted)
    {
        var column = editor.Columns(sheet).FirstOrDefault(item => item.Field == key.Field);
        if (accepted && column is null) return;
        var id = EnsureIdentity(row);
        var before = MemberSheetCells.Read(row, key.Field);
        if (accepted)
            MemberSheetCells.Write(row, key.Field, MemberSheetCells.Parse(column!, suggestion.Proposed));
        var after = MemberSheetCells.Read(row, key.Field);
        MemberLineage.AppendSuggestionDecisionEvent(Lineage(), sheet, id, key.Field, before,
            JsonValue.Create(suggestion.Proposed), after, new SuggestionDecisionEventOptions
            {
                Decision = accepted ? MemberLineage.DecisionAccepted : MemberLineage.DecisionRejected,
                SuggestionSource = suggestion.Rule.Length == 0 ? "derived_id" : "rule",
                RuleVersion = suggestion.Rule.Length == 0 ? null : suggestion.Rule,
                Reason = suggestion.Reason
            });
    }

    private void RemoveDuplicate(string sheet, List<MemberRow> rows, int index)
    {
        var row = rows[index];
        if (!row.IsBlank())
            MemberLineage.AppendStructuralEvent(Lineage(), MemberLineage.OperationDuplicateRowRemoved,
                sheetName: sheet, memberRowId: EnsureIdentity(row), rowOrigin: row.RowOrigin,
                metadata: new JsonObject { ["reason"] = "cleanup_duplicate_removal" });
        rows.RemoveAt(index);
    }

    private static string EnsureIdentity(MemberRow row)
    {
        MemberLineage.EnsureMemberIdentity(new MemberRowIdentity(row), MemberLineage.RowOriginLegacyBaseline);
        return row.MemberRowId;
    }

    private QuoteLineage Lineage() =>
        state.ActiveQuote.Members.Lineage = MemberLineage.EnsureQuoteLineage(state.ActiveQuote.Members.Lineage);
}
