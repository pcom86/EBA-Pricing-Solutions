#nullable enable

using System.Collections.Generic;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Import;

public static class CtrMemberSheetWriter
{
    public static IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> Write(
        IReadOnlyList<MemberRow> rows,
        IReadOnlyList<MemberSheetColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(columns);
        var cells = new Dictionary<(int Row, int Column), CtrCellValue?>();
        cells[(1, 5)] = CtrCellValue.Text("Not Checked");
        WriteHeaders(cells, columns);
        WriteRows(cells, rows, columns);
        return cells;
    }

    private static void WriteHeaders(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        IReadOnlyList<MemberSheetColumn> columns)
    {
        for (var index = 0; index < columns.Count; index++)
        {
            cells[(2, index + 1)] = CtrCellValue.Text(columns[index].Header);
        }
    }

    private static void WriteRows(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        IReadOnlyList<MemberRow> rows,
        IReadOnlyList<MemberSheetColumn> columns)
    {
        var outputRow = 3;
        foreach (var member in rows)
        {
            if (member.IsBlank())
            {
                continue;
            }

            WriteMember(cells, member, columns, outputRow);
            outputRow++;
        }
    }

    private static void WriteMember(
        IDictionary<(int Row, int Column), CtrCellValue?> cells,
        MemberRow member,
        IReadOnlyList<MemberSheetColumn> columns,
        int row)
    {
        for (var index = 0; index < columns.Count; index++)
        {
            var field = columns[index].Field;
            if (field is not null)
            {
                cells[(row, index + 1)] = FieldValue(member, field);
            }
        }
    }

    private static CtrCellValue FieldValue(MemberRow member, string field) =>
        field switch
        {
            "name" => CtrCellValue.Text(member.Name),
            "member_id" => CtrCellValue.Text(member.MemberId),
            "gender" => CtrCellValue.Text(member.Gender),
            "dob" => CtrCellValue.Text(member.Dob),
            "salary" => Number(member.Salary),
            "status" => CtrCellValue.Text(member.Status),
            "date_of_disability" => CtrCellValue.Text(member.DateOfDisability),
            "gla_cat" => Integer(member.GlaCat),
            "fc_cat" => Integer(member.FcCat),
            "gip_cat" => Integer(member.GipCat),
            "tip_cat" => Integer(member.TipCat),
            "marital_status" => CtrCellValue.Text(member.MaritalStatus),
            "dob_flag" => CtrCellValue.Text(member.DobFlag),
            "sal_flag" => CtrCellValue.Text(member.SalFlag),
            "master_flag" => CtrCellValue.Text(member.MasterFlag),
            "comment" => CtrCellValue.Text(member.Comment),
            "category_flag" => Integer(member.CategoryFlag),
            "nra" => Number(member.Nra),
            "hcc_waiver" => CtrCellValue.Text(member.HccWaiver),
            "waiver_pct" => Number(member.WaiverPct),
            _ => CtrCellValue.Text(string.Empty)
        };

    private static CtrCellValue Integer(int? value) =>
        value is { } number
            ? CtrCellValue.Integer(number)
            : CtrCellValue.Text(string.Empty);

    private static CtrCellValue Number(double? value) =>
        value is { } number
            ? CtrCellValue.Number(number)
            : CtrCellValue.Text(string.Empty);

    private static CtrCellValue Number(decimal? value) =>
        value is { } number
            ? CtrCellValue.Number(number)
            : CtrCellValue.Text(string.Empty);
}
