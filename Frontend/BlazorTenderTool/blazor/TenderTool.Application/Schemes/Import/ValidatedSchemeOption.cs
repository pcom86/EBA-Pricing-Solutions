#nullable enable

namespace TenderTool.Application.Schemes.Import;

public sealed record ValidatedSchemeOption(
    SchemeReferenceList List,
    string Value,
    string NormalizedValue,
    int DisplayOrder);
