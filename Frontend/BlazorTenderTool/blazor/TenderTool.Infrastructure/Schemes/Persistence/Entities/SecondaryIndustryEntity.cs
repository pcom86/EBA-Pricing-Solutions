#nullable enable

namespace TenderTool.Infrastructure.Schemes.Persistence.Entities;

public sealed class SecondaryIndustryEntity
    : AuditedReferenceEntity
{
    public Guid PrimaryIndustryId { get; set; }

    public ReferenceOptionEntity PrimaryIndustry { get; set; } =
        null!;

    public string Value { get; set; } = string.Empty;

    public string NormalizedValue { get; set; } =
        string.Empty;

    public int DisplayOrder { get; set; }
}
