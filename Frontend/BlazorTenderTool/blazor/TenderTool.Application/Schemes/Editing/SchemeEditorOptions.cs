#nullable enable

namespace TenderTool.Application.Schemes.Editing;

public sealed record SchemeEditorOptions(
    SchemeReferenceOptions Reference,
    IReadOnlyList<string> Doers,
    IReadOnlyList<string> Checkers,
    IReadOnlyList<string> SecondaryIndustries,
    IReadOnlyList<CommissionBand> CommissionBands);
