#nullable enable

using System.Collections.Generic;

namespace TenderTool.Domain.Rules;

public sealed record BandIssue(
    int Row,
    IReadOnlyList<string> Fields,
    string Message,
    int? OtherRow = null);
