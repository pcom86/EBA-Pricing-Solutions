#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Members;

internal sealed class MemberRowIdentity(MemberRow row) : IMemberLineageRow
{
    public string? MemberRowId { get => row.MemberRowId; set => row.MemberRowId = value ?? ""; }
    public string? RowOrigin { get => row.RowOrigin; set => row.RowOrigin = value ?? ""; }
    public string? ParentMemberRowId { get => row.ParentMemberRowId; set => row.ParentMemberRowId = value ?? ""; }
    public long? SourceRowNumber
    {
        get => row.SourceRowNumber;
        set => row.SourceRowNumber = value is null ? null : checked((int)value.Value);
    }

    public bool IsBlank() => row.IsBlank();
}
