#nullable enable

namespace TenderTool.Domain.Orb;

public sealed record OrbFieldInfo(
    string Key,
    string? Kind,
    string? OptionGroup,
    string? Label,
    string? Section,
    string? Notes)
{
    public OrbFieldKind FieldKind => Kind switch
    {
        "dropdown" => OrbFieldKind.Dropdown,
        "conditional_dropdown" => OrbFieldKind.ConditionalDropdown,
        "numeric_free" => OrbFieldKind.NumericFree,
        _ => OrbFieldKind.Other
    };
}
