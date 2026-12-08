#nullable enable

namespace TenderTool.Application.Schemes.Import;

/// <summary>
/// Dropdown lists. Each property name matches a SchemeReferenceList member.
/// QuoteNumber values are JSON strings such as "1" so they match the stored option value.
/// </summary>
public sealed record SchemeReferenceSnapshotOptions
{
    public required IReadOnlyList<string> QuoteType { get; init; }

    public required IReadOnlyList<string> QuoteGroup { get; init; }

    public required IReadOnlyList<string> QuoteNumber { get; init; }

    public required IReadOnlyList<string> Intermediary { get; init; }

    public required IReadOnlyList<string> Branch { get; init; }

    public required IReadOnlyList<string> CommissionScale { get; init; }

    public required IReadOnlyList<string> PremiumFrequency { get; init; }

    public required IReadOnlyList<string> FeeStructure { get; init; }

    public required IReadOnlyList<string> PrimaryIndustry { get; init; }

    public required IReadOnlyList<string> Region { get; init; }

    public required IReadOnlyList<string> SalaryDefinition { get; init; }
}
