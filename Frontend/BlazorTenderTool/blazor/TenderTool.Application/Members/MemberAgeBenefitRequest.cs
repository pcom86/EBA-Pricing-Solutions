#nullable enable

using TenderTool.Domain.Calculators;

namespace TenderTool.Application.Members;

public sealed record MemberAgeBenefitRequest
{
    public required string Sheet { get; init; }
    public required int Category { get; init; }
    public required string Output { get; init; }
    public required DateOnly CalculationDate { get; init; }
    public bool NextBirthday { get; init; }
    public IReadOnlyList<AgeBand>? Bands { get; init; }
    public string? Formula { get; init; }
    public double? FormulaCap { get; init; }
}
