#nullable enable

namespace TenderTool.Application.Dashboard;

public sealed record TenderDashboardSummary(
    bool IsEmpty,
    IReadOnlyList<TenderDashboardSummary.Header> Headers,
    IReadOnlyList<string> ProductCodes,
    IReadOnlyList<TenderDashboardSummary.MatrixRow> Matrix,
    IReadOnlyList<string> UnrecognizedProducts,
    IReadOnlyList<TenderDashboardSummary.Mapping> Mappings,
    IReadOnlyList<TenderDashboardSummary.Notice> Variations,
    IReadOnlyList<TenderDashboardSummary.Notice> Assumptions,
    IReadOnlyList<TenderDashboardSummary.Notice> Attention)
{
    public sealed record Header(string Label, string Value);

    public sealed record MatrixRow(string Category, IReadOnlySet<string> Products);

    public sealed record Mapping(string Extracted, string Current);

    public sealed record Notice(string Label, string Detail);
}
