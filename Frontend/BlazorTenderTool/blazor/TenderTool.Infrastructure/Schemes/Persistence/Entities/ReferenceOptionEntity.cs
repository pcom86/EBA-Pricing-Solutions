#nullable enable

using TenderTool.Application.Schemes;

namespace TenderTool.Infrastructure.Schemes.Persistence.Entities;

public sealed class ReferenceOptionEntity
    : AuditedReferenceEntity
{
    public SchemeReferenceList List { get; set; }

    public string Value { get; set; } = string.Empty;

    public string NormalizedValue { get; set; } =
        string.Empty;

    public int DisplayOrder { get; set; }
}
