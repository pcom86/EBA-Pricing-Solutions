#nullable enable

using System.Text.Json.Nodes;

namespace TenderTool.Domain.Rules;

public sealed class MemberRow
{
    public string Name { get; set; } = string.Empty;

    public string MemberId { get; set; } = string.Empty;

    public string Gender { get; set; } = string.Empty;

    public string Dob { get; set; } = string.Empty;

    public double? Salary { get; set; }

    public string Status { get; set; } = string.Empty;

    public string DateOfDisability { get; set; } = string.Empty;

    public int? GlaCat { get; set; }

    public int? FcCat { get; set; }

    public int? GipCat { get; set; }

    public int? TipCat { get; set; }

    public string MaritalStatus { get; set; } = string.Empty;

    public string DobFlag { get; set; } = string.Empty;

    public string SalFlag { get; set; } = string.Empty;

    public string MasterFlag { get; set; } = string.Empty;

    public string Comment { get; set; } = string.Empty;

    public string MemberRowId { get; set; } = string.Empty;

    public int? SourceRowNumber { get; set; }

    public string RowOrigin { get; set; } = string.Empty;

    public string ParentMemberRowId { get; set; } = string.Empty;

    public int? CategoryFlag { get; set; }

    public decimal? Nra { get; set; }

    public string HccWaiver { get; set; } = string.Empty;

    public double? WaiverPct { get; set; }

    public JsonObject Computed { get; set; } = [];

    public bool IsBlank()
    {
        return MemberText.IsBlank(Name)
            && MemberText.IsBlank(MemberId)
            && MemberText.IsBlank(Gender)
            && MemberText.IsBlank(Dob)
            && !Salary.HasValue
            && MemberText.IsBlank(Status)
            && MemberText.IsBlank(DateOfDisability)
            && !GlaCat.HasValue
            && !FcCat.HasValue
            && !GipCat.HasValue
            && !TipCat.HasValue
            && MemberText.IsBlank(MaritalStatus);
    }
}
