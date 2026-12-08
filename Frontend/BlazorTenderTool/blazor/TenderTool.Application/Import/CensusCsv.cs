#nullable enable

namespace TenderTool.Application.Import;

public sealed record CensusCsv(
    IReadOnlyList<CensusCsvRow> Rows,
    string Encoding,
    bool HeaderSkipped,
    int BlankRowsSkipped);
