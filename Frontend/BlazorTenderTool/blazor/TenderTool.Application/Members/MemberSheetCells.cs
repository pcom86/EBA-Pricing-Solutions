#nullable enable

using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Members;

internal static class MemberSheetCells
{
    public static bool IsEditable(MemberSheetColumn column) =>
        column.Field is not null
        && column.Kind is not (MemberSheetColumnKind.ReadOnly or MemberSheetColumnKind.Calculated);

    public static JsonNode? Parse(MemberSheetColumn column, string text) => column.Kind switch
    {
        MemberSheetColumnKind.Number => Number(text),
        MemberSheetColumnKind.Integer => Integer(text),
        MemberSheetColumnKind.Date => JsonValue.Create(
            Coerce.ParseDate(text)?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? text),
        _ => JsonValue.Create(text)
    };

    public static JsonNode? Read(MemberRow row, string field) => field switch
    {
        "name" => JsonValue.Create(row.Name),
        "member_id" => JsonValue.Create(row.MemberId),
        "gender" => JsonValue.Create(row.Gender),
        "dob" => JsonValue.Create(row.Dob),
        "salary" => JsonValue.Create(row.Salary),
        "status" => JsonValue.Create(row.Status),
        "date_of_disability" => JsonValue.Create(row.DateOfDisability),
        "gla_cat" => JsonValue.Create(row.GlaCat),
        "fc_cat" => JsonValue.Create(row.FcCat),
        "gip_cat" => JsonValue.Create(row.GipCat),
        "tip_cat" => JsonValue.Create(row.TipCat),
        "marital_status" => JsonValue.Create(row.MaritalStatus),
        "dob_flag" => JsonValue.Create(row.DobFlag),
        "sal_flag" => JsonValue.Create(row.SalFlag),
        "master_flag" => JsonValue.Create(row.MasterFlag),
        "comment" => JsonValue.Create(row.Comment),
        "category_flag" => JsonValue.Create(row.CategoryFlag),
        "nra" => JsonValue.Create(row.Nra),
        "hcc_waiver" => JsonValue.Create(row.HccWaiver),
        "waiver_pct" => JsonValue.Create(row.WaiverPct),
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };

    public static void Write(MemberRow row, string field, JsonNode? value)
    {
        switch (field)
        {
            case "name": row.Name = Text(value); break;
            case "member_id": row.MemberId = Text(value); break;
            case "gender": row.Gender = Text(value); break;
            case "dob": row.Dob = Text(value); break;
            case "salary": row.Salary = value?.GetValue<double>(); break;
            case "status": row.Status = Text(value); break;
            case "date_of_disability": row.DateOfDisability = Text(value); break;
            case "gla_cat": row.GlaCat = value?.GetValue<int>(); break;
            case "fc_cat": row.FcCat = value?.GetValue<int>(); break;
            case "gip_cat": row.GipCat = value?.GetValue<int>(); break;
            case "tip_cat": row.TipCat = value?.GetValue<int>(); break;
            case "marital_status": row.MaritalStatus = Text(value); break;
            case "dob_flag": row.DobFlag = Text(value); break;
            case "sal_flag": row.SalFlag = Text(value); break;
            case "category_flag": row.CategoryFlag = value?.GetValue<int>(); break;
            case "nra":
                row.Nra = value is null
                    ? null
                    : decimal.Parse(
                        value.ToString(),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture);
                break;
            case "hcc_waiver": row.HccWaiver = Text(value); break;
            case "waiver_pct": row.WaiverPct = value?.GetValue<double>(); break;
            default: throw new ArgumentOutOfRangeException(nameof(field));
        }
    }

    public static string Display(MemberRow row, MemberSheetColumn column)
    {
        if (column.Kind == MemberSheetColumnKind.Calculated)
        {
            var computed = row.Computed[column.Header];
            return computed is not null
                && double.TryParse(computed.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                    ? number.ToString("N2", CultureInfo.InvariantCulture)
                    : computed?.ToString() ?? "";
        }
        var value = column.Field is null ? null : Read(row, column.Field);
        return value?.ToString() ?? "";
    }

    private static string Text(JsonNode? value) => value?.GetValue<string>() ?? "";

    private static JsonNode? Number(string text)
    {
        if (Coerce.AsNum(text, asInt: false) is not double number) return null;
        if (!double.IsFinite(number)) throw new InvalidOperationException("The number must be finite.");
        return JsonValue.Create(number);
    }

    private static JsonNode? Integer(string text)
    {
        try
        {
            return Coerce.AsNum(text, asInt: true) is BigInteger value
                ? JsonValue.Create(checked((int)value))
                : null;
        }
        catch (OverflowException exception)
        {
            throw new InvalidOperationException("The whole number is out of range.", exception);
        }
    }
}
