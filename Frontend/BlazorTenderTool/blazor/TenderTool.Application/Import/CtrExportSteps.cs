#nullable enable

using System.Collections.Generic;
using System.Linq;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Products;

namespace TenderTool.Application.Import;

internal static class CtrExportSteps
{
    internal static IReadOnlyList<CtrWorkbookWriter.WorkbookSheet> BuildSheets(
        AppState state,
        Quote quote,
        ProductRegistry products)
    {
        var sheets = new List<CtrWorkbookWriter.WorkbookSheet>
        {
            new(
                "Scheme Details - Save",
                CtrSchemeDetailsWriter.Write(state, quote),
                CtrSchemeDetailsTables.DateColumns),
            new("CatInput-Save", CtrCatinputWriter.Write(state, quote, products))
        };
        AddMemberSheets(sheets, quote.Members);
        return sheets;
    }

    internal static IReadOnlyDictionary<string, IEnumerable<TenderTool.Domain.Core.MemberLineageRow?>> MemberBook(
        MemberCensus members)
    {
        var memberBook = new Dictionary<string, IEnumerable<TenderTool.Domain.Core.MemberLineageRow?>>(
            System.StringComparer.Ordinal);
        foreach (var sheet in MemberData.AllSheets)
        {
            memberBook[sheet] = members.GetSheetRows(sheet)
                .Select(row => (TenderTool.Domain.Core.MemberLineageRow?)ToLineageRow(row))
                .ToArray();
        }

        return memberBook;
    }

    private static void AddMemberSheets(
        ICollection<CtrWorkbookWriter.WorkbookSheet> sheets,
        MemberCensus members)
    {
        foreach (var sheetName in MemberData.AllSheets)
        {
            var cells = CtrMemberSheetWriter.Write(
                members.GetSheetRows(sheetName),
                MemberData.ColumnsFor(sheetName));
            sheets.Add(new CtrWorkbookWriter.WorkbookSheet(sheetName, cells));
        }
    }

    private static TenderTool.Domain.Core.MemberLineageRow ToLineageRow(MemberRow row) =>
        new()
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
            WaiverPct = row.WaiverPct,
            Computed = (System.Text.Json.Nodes.JsonObject)row.Computed.DeepClone()
        };
}
