#nullable enable

namespace TenderTool.Domain.Rules;

public sealed record CategoryDetailFieldReference
{
    public string ProductGroup { get; init; } = "";
    public string? SubBlock { get; init; }
    public string FieldKey { get; init; } = "";
    public string Label { get; init; } = "";
    public string Kind { get; init; } = "";
    public string? OptionGroup { get; init; }
    public string? NumType { get; init; }
    public string? Notes { get; init; }
}
