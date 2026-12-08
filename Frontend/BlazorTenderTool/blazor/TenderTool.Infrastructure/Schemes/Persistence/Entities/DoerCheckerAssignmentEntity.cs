#nullable enable

namespace TenderTool.Infrastructure.Schemes.Persistence.Entities;

public sealed class DoerCheckerAssignmentEntity
    : AuditedReferenceEntity
{
    public string Role { get; set; } = string.Empty;

    public string NormalizedRole { get; set; } =
        string.Empty;

    public string QuoteType { get; set; } =
        string.Empty;

    public string NormalizedQuoteType { get; set; } =
        string.Empty;

    public string Name { get; set; } = string.Empty;

    public string NormalizedName { get; set; } =
        string.Empty;

    public int DisplayOrder { get; set; }
}
