#nullable enable

namespace TenderTool.Domain.Rules;

public sealed record CategoryFieldReference
{
    public string ProductCode { get; init; } = "";
    public string ProductLabel { get; init; } = "";
    public string? Variant { get; init; }
    public string FieldKey { get; init; } = "";
    public string Label { get; init; } = "";
    public string Section { get; init; } = "";
    public string Kind { get; init; } = "";
    public string? NumType { get; init; }
    public string? OptionGroup { get; init; }
    public string? Min { get; init; }
    public string? Max { get; init; }
    public string? CapGroup { get; init; }
    public string? Editable { get; init; }
    public string? Default { get; init; }
    public string? EnabledWhen { get; init; }
    public string? Notes { get; init; }
}
