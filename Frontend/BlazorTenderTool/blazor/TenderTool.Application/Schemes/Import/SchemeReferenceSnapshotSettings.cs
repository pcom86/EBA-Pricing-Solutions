#nullable enable

namespace TenderTool.Application.Schemes.Import;

public sealed record SchemeReferenceSnapshotSettings
{
    public required DateOnly EffectiveDataMinimumDate { get; init; }

    public required DateOnly CalculationMinimumDate { get; init; }

    public required DateOnly CommencementMinimumDate { get; init; }
}
