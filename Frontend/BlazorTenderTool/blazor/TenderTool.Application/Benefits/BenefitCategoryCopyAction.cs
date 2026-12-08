#nullable enable

using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Benefits;

public sealed class BenefitCategoryCopyAction(AppState state)
{
    public Quote ActiveQuote => state.ActiveQuote;

    public Category? Next(string productCode, int? sourceCode)
    {
        var allocated = state.Categories.Items
            .Where(category => state.ActiveQuote.IsAllocated(productCode, category.Id))
            .ToArray();
        var index = Array.FindIndex(allocated, category => category.Id.Value == sourceCode);
        return index >= 0 && index + 1 < allocated.Length ? allocated[index + 1] : null;
    }

    public bool TryCopy(string productCode, Quote owner, int sourceCode, int destinationCode)
    {
        if (!ReferenceEquals(owner, state.ActiveQuote)
            || owner.Benefit(productCode, new CategoryId(sourceCode)) is null
            || Next(productCode, sourceCode)?.Id.Value != destinationCode)
        {
            return false;
        }

        owner.CopyBenefitCategory(
            productCode, new CategoryId(sourceCode), new CategoryId(destinationCode), state.Categories);
        return true;
    }
}
