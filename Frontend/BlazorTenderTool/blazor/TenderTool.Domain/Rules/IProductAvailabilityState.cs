#nullable enable

namespace TenderTool.Domain.Rules;

public interface IProductAvailabilityState
{
    bool HasAllocatedCategories(string? productCode);
    string? VariantOf(string productCode);
}
