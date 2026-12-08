#nullable enable

namespace TenderTool.Domain.Core;

public sealed record MemberReplayComparisonResult(
    MemberReplayResult Replay,
    MemberReplayComparisonStatus Status,
    bool? MatchesCurrent,
    string? ReplayedHash,
    string? CurrentHash,
    int ReplayedRowCount,
    int CurrentRowCount);
