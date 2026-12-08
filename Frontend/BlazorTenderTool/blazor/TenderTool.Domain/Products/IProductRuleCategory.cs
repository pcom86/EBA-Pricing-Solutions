#nullable enable

namespace TenderTool.Domain.Products;

public interface IProductRuleCategory : IProductCategoryData
{
    bool TryGetFieldValue(string key, out ProductFieldValue? value);
}
