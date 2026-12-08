#nullable enable

using Parquet.Schema;

namespace TenderTool.Infrastructure.Persistence;

public static class MemberStoreSchema
{
    public static readonly DataField<string> Name = new("name");
    public static readonly DataField<string> MemberId = new("member_id");
    public static readonly DataField<string> Gender = new("gender");
    public static readonly DataField<string> Dob = new("dob");
    public static readonly DataField<double> Salary = new("salary", nullable: true);
    public static readonly DataField<string> Status = new("status");
    public static readonly DataField<string> DateOfDisability = new("date_of_disability");
    public static readonly DataField<long> GlaCat = new("gla_cat", nullable: true);
    public static readonly DataField<long> FcCat = new("fc_cat", nullable: true);
    public static readonly DataField<long> GipCat = new("gip_cat", nullable: true);
    public static readonly DataField<long> TipCat = new("tip_cat", nullable: true);
    public static readonly DataField<string> MaritalStatus = new("marital_status");
    public static readonly DataField<string> DobFlag = new("dob_flag");
    public static readonly DataField<string> SalFlag = new("sal_flag");
    public static readonly DataField<string> MasterFlag = new("master_flag");
    public static readonly DataField<string> Comment = new("comment");
    public static readonly DataField<string> MemberRowId = new("member_row_id");
    public static readonly DataField<long> SourceRowNumber = new("source_row_number", nullable: true);
    public static readonly DataField<string> RowOrigin = new("row_origin");
    public static readonly DataField<string> ParentMemberRowId = new("parent_member_row_id");
    public static readonly DataField<long> CategoryFlag = new("category_flag", nullable: true);
    public static readonly DataField<double> Nra = new("nra", nullable: true);
    public static readonly DataField<string> HccWaiver = new("hcc_waiver");
    public static readonly DataField<double> WaiverPct = new("waiver_pct", nullable: true);

    public static ParquetSchema Schema { get; } = new(
        Name,
        MemberId,
        Gender,
        Dob,
        Salary,
        Status,
        DateOfDisability,
        GlaCat,
        FcCat,
        GipCat,
        TipCat,
        MaritalStatus,
        DobFlag,
        SalFlag,
        MasterFlag,
        Comment,
        MemberRowId,
        SourceRowNumber,
        RowOrigin,
        ParentMemberRowId,
        CategoryFlag,
        Nra,
        HccWaiver,
        WaiverPct);

    public static DataField? FindField(string name) => name switch
    {
        "name" => Name,
        "member_id" => MemberId,
        "gender" => Gender,
        "dob" => Dob,
        "salary" => Salary,
        "status" => Status,
        "date_of_disability" => DateOfDisability,
        "gla_cat" => GlaCat,
        "fc_cat" => FcCat,
        "gip_cat" => GipCat,
        "tip_cat" => TipCat,
        "marital_status" => MaritalStatus,
        "dob_flag" => DobFlag,
        "sal_flag" => SalFlag,
        "master_flag" => MasterFlag,
        "comment" => Comment,
        "member_row_id" => MemberRowId,
        "source_row_number" => SourceRowNumber,
        "row_origin" => RowOrigin,
        "parent_member_row_id" => ParentMemberRowId,
        "category_flag" => CategoryFlag,
        "nra" => Nra,
        "hcc_waiver" => HccWaiver,
        "waiver_pct" => WaiverPct,
        _ => null
    };
}
