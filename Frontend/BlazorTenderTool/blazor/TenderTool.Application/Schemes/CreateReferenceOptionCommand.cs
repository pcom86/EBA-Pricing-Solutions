#nullable enable

namespace TenderTool.Application.Schemes;

public sealed record CreateReferenceOptionCommand(
    SchemeReferenceList List,
    string Value,
    int DisplayOrder,
    string ChangeReason);
