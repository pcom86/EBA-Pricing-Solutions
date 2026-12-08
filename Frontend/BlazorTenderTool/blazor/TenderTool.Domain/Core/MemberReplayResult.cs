#nullable enable

using System.Collections.Generic;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Core;

public sealed record MemberReplayResult(
    MemberReplayStatus Status,
    IReadOnlyList<MemberRow> Rows,
    IReadOnlyList<string?> AppliedEventIds,
    IReadOnlyList<string?> IgnoredEventIds,
    IReadOnlyList<string?> BoundaryEventIds,
    IReadOnlyList<string> Notes);
