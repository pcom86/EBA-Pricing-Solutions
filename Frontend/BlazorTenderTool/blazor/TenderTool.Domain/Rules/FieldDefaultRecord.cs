#nullable enable

namespace TenderTool.Domain.Rules;

public sealed record FieldDefaultRecord(
    string? ProductCode,
    string? FieldKey,
    string? VariantKey,
    string? DefaultValue,
    string? ValueType);
