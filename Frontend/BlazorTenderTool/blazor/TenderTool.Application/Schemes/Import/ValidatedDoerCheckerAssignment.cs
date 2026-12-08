#nullable enable

namespace TenderTool.Application.Schemes.Import;

public sealed record ValidatedDoerCheckerAssignment(
    string Role,
    string NormalizedRole,
    string QuoteType,
    string NormalizedQuoteType,
    string Name,
    string NormalizedName,
    int DisplayOrder);
