#nullable enable

namespace TenderTool.Application.Import;

public sealed record CensusCsvRow(
    int SourceRowNumber,
    IReadOnlyList<string> Cells);
