#nullable enable

namespace TenderTool.Application.Schemes;

/// <summary>
/// Identifies an administrable Scheme reference-data list.
/// Values within each list remain database driven.
/// </summary>
public enum SchemeReferenceList
{
    QuoteType,
    QuoteGroup,
    QuoteNumber,
    Intermediary,
    Branch,
    CommissionScale,
    PremiumFrequency,
    FeeStructure,
    PrimaryIndustry,
    Region,
    SalaryDefinition,
}
