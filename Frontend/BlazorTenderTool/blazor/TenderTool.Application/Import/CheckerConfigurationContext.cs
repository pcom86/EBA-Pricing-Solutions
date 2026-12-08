#nullable enable

using TenderTool.Domain.Categories;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Import;

internal sealed record CheckerConfigurationContext(
    Quote Quote,
    CategoryId Category,
    string CategoryText,
    Product Product,
    int CtrRow,
    IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> Cells)
{
    private IProductCategoryData? _defaultBenefit;

    public bool Active => Quote.IsAllocated(Product.Code, Category);
    public string? Variant => Quote.VariantOf(Product.Code);
    public IProductCategoryData? Benefit => Quote.Benefit(Product.Code, Category);
    public IProductCategoryData DefaultBenefit => _defaultBenefit ??= Product.NewFor(Variant);
}
