#nullable enable

namespace TenderTool.Domain.Rules;

public sealed record IdDerivation(
    string CorrectedId,
    bool ZeroRestored,
    string Gender,
    DateOnly? Dob,
    bool DobAmbiguous);
