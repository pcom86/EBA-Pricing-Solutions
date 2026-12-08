#nullable enable

namespace TenderTool.Domain.Products;

public sealed record Variant(
    string Key,
    string Label,
    string? Basis = null);
