#nullable enable

namespace TenderTool.Domain.Products;

public interface IProductCategoryData
{
    bool HasVariantField { get; }
    string? Variant { get; set; }
    bool HasField(string key);
    void SetFieldValue(string key, ProductFieldValue? value);
}
