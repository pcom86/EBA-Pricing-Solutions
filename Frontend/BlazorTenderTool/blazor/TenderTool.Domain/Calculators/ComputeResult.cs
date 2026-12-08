#nullable enable

namespace TenderTool.Domain.Calculators;

public sealed record ComputeResult(
    IReadOnlyList<int> Matched,
    IReadOnlyDictionary<int, double> Values)
{
    public int Calculated => Values.Count;

    public int Skipped => Matched.Count - Values.Count;
}
