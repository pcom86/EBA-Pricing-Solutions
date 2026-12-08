#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Import;

internal static class CheckerMemberChanges
{
    public static CtrWorkbookWriter.WorkbookSheet Create(MemberCensus members)
    {
        var sheet = new CheckerSheet();
        sheet.Add("Member reference", "Product/sheet", "Change type", "Field", "Original value",
            "Suggested value", "Final value", "Reason", "Decision", "Source", "Recorded at", "Structural details");
        var events = members.Lineage is { } lineage ? MemberLineage.ChangeEvents(lineage) : null;
        if (events is null || events.Count == 0)
        {
            sheet.Add("No recorded changes. This does not prove that no changes occurred.");
            return sheet.Build("Member Changes & Assumptions");
        }

        for (var index = 0; index < events.Count; index++)
            AddEvent(sheet, members, events[index]!.AsObject(), index);
        return sheet.Build("Member Changes & Assumptions");
    }

    private static void AddEvent(CheckerSheet sheet, MemberCensus members, JsonObject item, int index)
    {
        var field = CheckerPrivacy.Property(item, "field_name");
        var sheetName = CheckerPrivacy.Property(item, "sheet_name");
        var source = Recorded(CheckerPrivacy.Property(item, "change_source"));
        var suggestionSource = CheckerPrivacy.Property(item, "suggestion_source");
        if (suggestionSource.Length > 0) source += " / " + suggestionSource;
        sheet.Add(Reference(members, item, sheetName, index), Recorded(sheetName),
            CheckerPrivacy.Property(item, "operation").Replace('_', ' '), field.Replace('_', ' '),
            CheckerPrivacy.Value(item["previous_value"], field),
            CheckerPrivacy.Value(item["suggested_value"], field),
            CheckerPrivacy.Value(item["final_value"], field),
            Recorded(CheckerPrivacy.Property(item["metadata"], "reason")),
            Recorded(CheckerPrivacy.Property(item, "decision")), source,
            Recorded(CheckerPrivacy.Property(item, "changed_at")), Details(item["metadata"]));
    }

    private static string Details(JsonNode? metadata)
    {
        var parts = new List<string>();
        foreach (var key in new[] { "replaced_row_count", "imported_row_count", "derived_row_count", "removed_row_count" }) // standards-allow: HARDCODED_LIST -- structural lineage metadata keys, not business options
            if (metadata?[key] is JsonValue value && value.TryGetValue<int>(out var count))
                parts.Add($"{key.Replace('_', ' ')}: {count}");
        return parts.Count == 0 ? "Not recorded" : string.Join("; ", parts);
    }

    private static string Recorded(string value) => value.Length == 0 ? "Not recorded" : value;

    private static string Reference(MemberCensus members, JsonObject item, string sheet, int index)
    {
        var id = item["member_row_id"] is JsonValue value && value.TryGetValue<string>(out var text)
            ? text : string.Empty;
        if (id.Length > 0 && MemberData.AllSheets.Contains(sheet, StringComparer.Ordinal))
        {
            var rowNumber = 3;
            foreach (var row in members.GetSheetRows(sheet))
            {
                if (row.IsBlank()) continue;
                if (row.MemberRowId == id) return $"CTR row {rowNumber}";
                rowNumber++;
            }
        }
        return $"Not in current sheet or not recorded (event {index + 1})";
    }
}
