#nullable enable

namespace TenderTool.Application.Schemes;

public sealed record UpdateReferenceOptionCommand(
    Guid Id,
    string Value,
    int DisplayOrder,
    bool IsActive,
    string ExpectedConcurrencyToken,
    string ChangeReason);
