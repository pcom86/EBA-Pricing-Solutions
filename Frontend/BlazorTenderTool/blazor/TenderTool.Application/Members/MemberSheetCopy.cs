#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Members;

public sealed class MemberSheetCopy(AppState state)
{
    public IReadOnlyList<string> Copy(IReadOnlyCollection<string> families)
    {
        ArgumentNullException.ThrowIfNull(families);
        var book = state.ActiveQuote.Members;
        var previousCounts = MemberData.FamilyCodes.ToDictionary(
            family => family,
            family => book.GetSheetRows($"{MemberData.MasterSheet} - {family}").Count(row => !row.IsBlank()),
            StringComparer.Ordinal);
        var written = MemberData.CopyMasterToSheets(book, families);
        if (written.Count == 0) return written;
        var lineage = book.Lineage = MemberLineage.EnsureQuoteLineage(book.Lineage);
        foreach (var family in written)
        {
            var sheet = MemberData.AllSheets.Single(name => name == $"{MemberData.MasterSheet} - {family}");
            var rows = book.GetSheetRows(sheet);
            MemberLineage.AppendStructuralEvent(lineage, MemberLineage.OperationSheetDerived,
                sheetName: sheet, sourceSheet: MemberData.MasterSheet,
                affectedMemberRowIds: rows.Select(row => row.MemberRowId),
                metadata: new JsonObject
                {
                    ["family"] = family,
                    ["derived_row_count"] = rows.Count,
                    ["replaced_row_count"] = previousCounts[family]
                });
        }
        return written;
    }
}
