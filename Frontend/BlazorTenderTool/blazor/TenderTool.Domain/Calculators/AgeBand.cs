#nullable enable

namespace TenderTool.Domain.Calculators;

public sealed record AgeBand(
    double MinAge,
    double MaxAge,
    string Kind = AgeBenefit.BandFlat,
    double Value = 0,
    double? Cap = null);
