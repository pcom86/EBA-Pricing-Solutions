#nullable enable

using TenderTool.Domain.Quotes;

namespace TenderTool.Domain.Rules;

public sealed record MemberDataBenefit : IBenefitValue
{
    public MemberNraSetting? Nra { get; init; }

    public bool DeferredRetirals { get; init; }

    public double? DeferredRetirementAge { get; init; }

    public IBenefitValue Copy() => this with { };
}
