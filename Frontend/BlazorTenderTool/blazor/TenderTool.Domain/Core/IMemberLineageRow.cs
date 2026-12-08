#nullable enable

namespace TenderTool.Domain.Core;

public interface IMemberLineageRow
{
    string? MemberRowId { get; set; }

    long? SourceRowNumber { get; set; }

    string? RowOrigin { get; set; }

    string? ParentMemberRowId { get; set; }

    bool IsBlank();
}
