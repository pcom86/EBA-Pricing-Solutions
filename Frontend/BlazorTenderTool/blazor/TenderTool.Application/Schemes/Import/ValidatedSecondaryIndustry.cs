#nullable enable

namespace TenderTool.Application.Schemes.Import;

public sealed record ValidatedSecondaryIndustry(
    string PrimaryIndustry,
    string NormalizedPrimaryIndustry,
    string Value,
    string NormalizedValue,
    int DisplayOrder);
