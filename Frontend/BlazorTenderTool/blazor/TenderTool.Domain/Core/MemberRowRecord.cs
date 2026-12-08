#nullable enable

using System.Text.Json.Nodes;

namespace TenderTool.Domain.Core;

public sealed record MemberRowRecord(
    string Name,
    string MemberId,
    string Gender,
    string Dob,
    double? Salary,
    string Status,
    string DateOfDisability,
    int? GlaCat,
    int? FcCat,
    int? GipCat,
    int? TipCat,
    string MaritalStatus,
    string DobFlag,
    string SalFlag,
    string MasterFlag,
    string Comment,
    string? MemberRowId,
    long? SourceRowNumber,
    string? RowOrigin,
    string? ParentMemberRowId,
    int? CategoryFlag,
    decimal? Nra,
    string HccWaiver,
    double? WaiverPct)
{
    internal JsonObject ToJsonObject()
    {
        return new JsonObject
        {
            ["name"] = JsonValue.Create(Name),
            ["member_id"] = JsonValue.Create(MemberId),
            ["gender"] = JsonValue.Create(Gender),
            ["dob"] = JsonValue.Create(Dob),
            ["salary"] = CanonicalNumber(Salary),
            ["status"] = JsonValue.Create(Status),
            ["date_of_disability"] = JsonValue.Create(DateOfDisability),
            ["gla_cat"] = JsonValue.Create(GlaCat),
            ["fc_cat"] = JsonValue.Create(FcCat),
            ["gip_cat"] = JsonValue.Create(GipCat),
            ["tip_cat"] = JsonValue.Create(TipCat),
            ["marital_status"] = JsonValue.Create(MaritalStatus),
            ["dob_flag"] = JsonValue.Create(DobFlag),
            ["sal_flag"] = JsonValue.Create(SalFlag),
            ["master_flag"] = JsonValue.Create(MasterFlag),
            ["comment"] = JsonValue.Create(Comment),
            ["member_row_id"] = JsonValue.Create(MemberRowId),
            ["source_row_number"] = JsonValue.Create(SourceRowNumber),
            ["row_origin"] = JsonValue.Create(RowOrigin),
            ["parent_member_row_id"] = JsonValue.Create(ParentMemberRowId),
            ["category_flag"] = JsonValue.Create(CategoryFlag),
            ["nra"] = JsonValue.Create(Nra),
            ["hcc_waiver"] = JsonValue.Create(HccWaiver),
            ["waiver_pct"] = CanonicalNumber(WaiverPct)
        };
    }

    private static JsonNode? CanonicalNumber(double? value)
    {
        return value is double number && double.IsNaN(number)
            ? null
            : JsonValue.Create(value);
    }
}
