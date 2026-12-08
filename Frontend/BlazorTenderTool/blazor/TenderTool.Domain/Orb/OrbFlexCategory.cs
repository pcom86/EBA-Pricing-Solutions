#nullable enable

namespace TenderTool.Domain.Orb;

public sealed class OrbFlexCategory
{
    public string Label { get; set; } = string.Empty;

    public decimal? Multiple { get; set; }
}
