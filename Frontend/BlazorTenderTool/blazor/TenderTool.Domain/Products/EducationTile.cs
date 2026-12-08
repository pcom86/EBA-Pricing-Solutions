#nullable enable

namespace TenderTool.Domain.Products;

public sealed record EducationTile
{
    public ProductFieldValue? CategoryName { get; init; }

    public ProductVariantTile Selection { get; init; } = new();
}
