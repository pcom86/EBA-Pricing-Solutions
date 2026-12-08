#nullable enable

namespace TenderTool.Domain.Benefits;

public sealed record AgeBand
{
    public int? StartAge { get; set; }
    public int? EndAge { get; set; }
    public decimal? Cover { get; set; }
}
