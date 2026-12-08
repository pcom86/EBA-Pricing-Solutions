#nullable enable

namespace TenderTool.Application.Schemes.Import;

public sealed record ValidatedSchemeReferenceSnapshot(
    string SourceType,
    string SourceName,
    int SourceSchemaVersion,
    DateOnly EffectiveDataMinimumDate,
    DateOnly CalculationMinimumDate,
    DateOnly CommencementMinimumDate,
    IReadOnlyList<ValidatedSchemeOption> Options,
    IReadOnlyList<ValidatedDoerCheckerAssignment> DoerCheckerAssignments,
    IReadOnlyList<ValidatedSecondaryIndustry> SecondaryIndustries,
    IReadOnlyList<ValidatedCommissionBand> CommissionBands);
