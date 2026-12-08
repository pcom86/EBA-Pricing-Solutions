#nullable enable

namespace TenderTool.Domain.Core;

public sealed record SchemeInputs
{
    public string QuoteType { get; init; } = "New Business";

    public string QuoteGroup { get; init; } = string.Empty;

    public int QuoteNumber { get; init; } = 1;

    public string Doer { get; init; } = string.Empty;

    public string Checker { get; init; } = string.Empty;

    public string SchemeName { get; init; } = string.Empty;

    public DateOnly? EffectiveDateOfData { get; init; }

    public DateOnly? CalcDate { get; init; }

    public DateOnly? Commencement { get; init; }

    public string Intermediary { get; init; } = "Broker";

    public string Broker { get; init; } = string.Empty;

    public string ClientManager { get; init; } = string.Empty;

    public string Branch { get; init; } = string.Empty;

    public bool AlexanderForbesScheme { get; init; }

    public string CommissionScaleCountry { get; init; } = "South Africa";

    public decimal? PctCommissionApplied { get; init; } = 1.0m;

    public bool InitialCommission { get; init; }

    public bool CollectionCommission { get; init; }

    public decimal? CollectionFeePctApi { get; init; }

    public bool IncludeVatOnCommission { get; init; }

    public bool NamibianStampDuty { get; init; }

    public string PremiumFrequency { get; init; } = "Monthly";

    public string FeeStructure { get; init; } = "Standard";

    public decimal? GlaAnnualRandFee { get; init; }

    public decimal? GlaAdminFeePctApi { get; init; }

    public string Industry { get; init; } = string.Empty;

    public string SecondaryIndustry { get; init; } = string.Empty;

    public string Country { get; init; } = string.Empty;

    public string SalaryDefinition { get; init; } = "Pensionable";

    public decimal? PearTgpPct { get; init; }
}
