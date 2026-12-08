#nullable enable

using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using TenderTool.Application.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Members;

public sealed class MasterCensusImporter(AppState state)
{
    public IReadOnlyList<MemberRow> Rows => state.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet);
    public IReadOnlyList<MemberSheetColumn> Columns => MemberData.ColumnsFor(MemberData.MasterSheet);

    public MasterCensusImportResult Import(byte[] content, string sourceName, bool confirmed)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);
        if (content.LongLength > CensusCsvReader.MaxFileBytes)
            throw new CensusCsvError("The selected census file exceeds the 250 MB limit.");
        var (text, encoding) = CensusCsvReader.DecodeCsvBytes(content);
        var parsed = CensusCsvReader.ParseCensusText(text, encoding);
        if (parsed.Rows.Count == 0)
            return new(false, false, 0, "The file contains no data rows; the sheet was left unchanged.");

        var members = state.ActiveQuote.Members;
        var existing = members.GetSheetRows(MemberData.MasterSheet).Count(row => !row.IsBlank());
        if (existing > 0 && !confirmed)
            return new(false, true, parsed.Rows.Count, $"Replace {existing:N0} existing rows with {parsed.Rows.Count:N0} imported rows?");
        if (members.Lineage?.InitialSnapshot is not null)
            return new(false, false, 0, "Initial Member Data has already been captured for this quote; replacement was refused.");

        var lineageRows = parsed.Rows.Select(ParseRow).ToArray();
        var lineage = MemberLineage.EnsureQuoteLineage(members.Copy().Lineage);
        var fileName = Path.GetFileName(sourceName);
        MemberLineage.CaptureInitialSnapshot(lineage, lineageRows, fileName, "csv");
        var ids = lineageRows.Select(row => row.MemberRowId)
            .Where(id => !string.IsNullOrEmpty(id)).Select(id => id!).ToArray();
        MemberLineage.AppendStructuralEvent(lineage, MemberLineage.OperationSheetImported,
            sheetName: MemberData.MasterSheet, affectedMemberRowIds: ids,
            metadata: new JsonObject
            {
                ["source_name"] = fileName,
                ["source_type"] = "csv",
                ["imported_row_count"] = ids.Length,
                ["replaced_row_count"] = existing
            });
        var rows = lineageRows.Select(ToMemberRow).ToArray();
        members.SetSheetRows(MemberData.MasterSheet, rows);
        members.Lineage = lineage;
        return new(true, false, rows.Length, $"Loaded {rows.Length:N0} rows into {MemberData.MasterSheet}.");
    }

    public static string CellText(MemberRow row, string? field) => field switch
    {
        "name" => row.Name,
        "member_id" => row.MemberId,
        "gender" => row.Gender,
        "dob" => row.Dob,
        "salary" => row.Salary?.ToString(CultureInfo.InvariantCulture) ?? "",
        "status" => row.Status,
        "date_of_disability" => row.DateOfDisability,
        "gla_cat" => row.GlaCat?.ToString(CultureInfo.InvariantCulture) ?? "",
        "fc_cat" => row.FcCat?.ToString(CultureInfo.InvariantCulture) ?? "",
        "gip_cat" => row.GipCat?.ToString(CultureInfo.InvariantCulture) ?? "",
        "tip_cat" => row.TipCat?.ToString(CultureInfo.InvariantCulture) ?? "",
        "marital_status" => row.MaritalStatus,
        "dob_flag" => row.DobFlag,
        "sal_flag" => row.SalFlag,
        "master_flag" => row.MasterFlag,
        "comment" => row.Comment,
        null => "",
        _ => throw new InvalidOperationException($"Unknown master census column: {field}.")
    };

    private MemberLineageRow ParseRow(CensusCsvRow source)
    {
        var row = new MemberLineageRow();
        var columns = Columns;
        for (var index = 0; index < Math.Min(columns.Count, source.Cells.Count); index++)
        {
            var column = columns[index];
            if (column.Kind is MemberSheetColumnKind.ReadOnly or MemberSheetColumnKind.Calculated)
                continue;
            SetCell(row, column.Field, source.Cells[index].Trim());
        }
        MemberLineage.EnsureMemberIdentity(row, MemberLineage.RowOriginCsvImport, source.SourceRowNumber);
        return row;
    }

    private static void SetCell(MemberLineageRow row, string? field, string text)
    {
        switch (field)
        {
            case null: break;
            case "name": row.Name = text; break;
            case "member_id": row.MemberId = text; break;
            case "gender": row.Gender = text; break;
            case "dob": row.Dob = DateText(text); break;
            case "salary": row.Salary = Number(text); break;
            case "status": row.Status = text; break;
            case "date_of_disability": row.DateOfDisability = DateText(text); break;
            case "gla_cat": row.GlaCat = Integer(text); break;
            case "fc_cat": row.FcCat = Integer(text); break;
            case "gip_cat": row.GipCat = Integer(text); break;
            case "tip_cat": row.TipCat = Integer(text); break;
            case "marital_status": row.MaritalStatus = text; break;
            case "dob_flag": row.DobFlag = text; break;
            case "sal_flag": row.SalFlag = text; break;
            default: throw new InvalidOperationException($"Unknown editable master census column: {field}.");
        }
    }

    private static string DateText(string text) =>
        Coerce.ParseDate(text)?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? text;

    private static double? Number(string text)
    {
        var value = Coerce.AsNum(text, asInt: false);
        if (value is not double number) return null;
        if (!double.IsFinite(number)) throw new CensusCsvError("A census number is not finite.");
        return number;
    }

    private static int? Integer(string text)
    {
        try
        {
            return Coerce.AsNum(text, asInt: true) is BigInteger value
                ? checked((int)value)
                : null;
        }
        catch (OverflowException exception)
        {
            throw new CensusCsvError("A census category number is out of range.", exception);
        }
    }

    private static MemberRow ToMemberRow(MemberLineageRow row) => new()
    {
        Name = row.Name, MemberId = row.MemberId, Gender = row.Gender, Dob = row.Dob,
        Salary = row.Salary, Status = row.Status, DateOfDisability = row.DateOfDisability,
        GlaCat = row.GlaCat, FcCat = row.FcCat, GipCat = row.GipCat, TipCat = row.TipCat,
        MaritalStatus = row.MaritalStatus, DobFlag = row.DobFlag, SalFlag = row.SalFlag,
        MemberRowId = row.MemberRowId ?? "", RowOrigin = row.RowOrigin ?? "",
        SourceRowNumber = row.SourceRowNumber is { } number ? checked((int)number) : null
    };
}
