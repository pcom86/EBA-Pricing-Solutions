#nullable enable

namespace TenderTool.Domain.Core;

public enum MemberReplayComparisonStatus
{
    NoInitial,
    Boundary,
    Verified,
    Mismatch
}
