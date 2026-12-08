#nullable enable

namespace TenderTool.Domain.Products;

public sealed record LsdbTile
{
    public bool HasCategoryName { get; init; }
    public ProductFieldValue? CategoryName { get; init; }
    public ProductVariantTile Selection { get; init; } = new();
}
