#nullable enable

using System;

namespace TenderTool.Domain.Products;

public sealed class ExtendedFamilyCategory : IProductCategoryData
{
    public string CategoryName { get; set; } = "";

    public bool HasVariantField => false;

    public string? Variant
    {
        get => null;
        set { }
    }

    public bool HasField(string key) =>
        string.Equals(key, "category_name", StringComparison.Ordinal);

    public void SetFieldValue(string key, ProductFieldValue? value)
    {
        if (HasField(key))
        {
            CategoryName = value?.Kind == ProductFieldValueKind.Text
                ? value.Value.TextValue ?? ""
                : "";
        }
    }
}
