#nullable enable

namespace TenderTool.Domain.Schemes;

public sealed record RatingSelections
{
    public string PrimaryIndustry { get; init; } = string.Empty;

    public string SecondaryIndustry { get; init; } = string.Empty;

    /// <summary>
    /// Rating region. This replaces the misleading legacy Python
    /// property name 'country'.
    /// </summary>
    public string RatingRegion { get; init; } = string.Empty;

    public string SalaryDefinition { get; init; } = "Pensionable";

    public decimal? PearTgpPercentage { get; init; }
}
