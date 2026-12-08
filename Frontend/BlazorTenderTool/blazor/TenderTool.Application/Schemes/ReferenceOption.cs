#nullable enable

namespace TenderTool.Application.Schemes;

/// <summary>
/// An administrable option presented by the Scheme UI.
/// </summary>
public sealed record ReferenceOption(
    Guid Id,
    SchemeReferenceList List,
    string Value,
    int DisplayOrder,
    bool IsActive,
    string ConcurrencyToken);
