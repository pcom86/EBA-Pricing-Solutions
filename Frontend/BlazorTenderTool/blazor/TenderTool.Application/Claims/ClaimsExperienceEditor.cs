#nullable enable

using TenderTool.Application.Persistence;
using TenderTool.Domain.Claims;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Claims;

public sealed class ClaimsExperienceEditor(
    AppState state, ProductRegistry products, LocalAutosaveSession autosave)
{
    public ClaimsProductHistory Load(Quote quote, string productCode)
    {
        EnsureEditable(quote, productCode);
        var existing = MatchingHistory(quote, productCode);
        var draft = existing?.Copy() ?? new ClaimsProductHistory();
        draft.ProductCode = productCode;
        return draft;
    }

    public async Task SaveAsync(Quote quote, ClaimsProductHistory draft, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        EnsureEditable(quote, draft.ProductCode);
        var existing = MatchingHistory(quote, draft.ProductCode);
        var index = existing is null ? quote.ClaimsHistories.Count : quote.ClaimsHistories.IndexOf(existing);
        var candidate = draft.Copy();
        if (existing is not null) quote.ClaimsHistories.RemoveAt(index);
        quote.ClaimsHistories.Insert(index, candidate);
        var saved = false;
        try
        {
            await autosave.SaveAsync(token);
            saved = true;
        }
        finally
        {
            if (!saved)
            {
                quote.ClaimsHistories.Remove(candidate);
                if (existing is not null) quote.ClaimsHistories.Insert(index, existing);
            }
        }
    }

    private ClaimsProductHistory? MatchingHistory(Quote quote, string productCode) =>
        quote.ClaimsHistories.SingleOrDefault(history =>
            products.Resolve(history.ProductCode).Product?.Code == productCode);

    private void EnsureEditable(Quote quote, string productCode)
    {
        if (!ReferenceEquals(quote, state.ActiveQuote)
            || products.Get(productCode) is null || !quote.IsProductInScope(productCode))
            throw new InvalidOperationException("The selected product is not allocated in the active quote.");
    }
}
