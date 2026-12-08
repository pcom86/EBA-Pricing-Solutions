#nullable enable

namespace TenderTool.Application.Schemes;

public sealed record SchemeReferenceOptions(
    IReadOnlyList<ReferenceOption> QuoteTypes,
    IReadOnlyList<ReferenceOption> QuoteGroups,
    IReadOnlyList<int> QuoteNumbers,
    IReadOnlyList<ReferenceOption> Intermediaries,
    IReadOnlyList<ReferenceOption> Branches,
    IReadOnlyList<ReferenceOption> CommissionScales,
    IReadOnlyList<ReferenceOption> PremiumFrequencies,
    IReadOnlyList<ReferenceOption> FeeStructures,
    IReadOnlyList<ReferenceOption> Industries,
    IReadOnlyList<ReferenceOption> Regions,
    IReadOnlyList<ReferenceOption> SalaryDefinitions,
    DateOnly EffectiveDataMinimumDate,
    DateOnly CalculationMinimumDate,
    DateOnly CommencementMinimumDate,
    ReferenceDataVersion Version);
