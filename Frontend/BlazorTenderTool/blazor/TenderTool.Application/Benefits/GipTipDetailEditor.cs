#nullable enable

using TenderTool.Application.Persistence;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Benefits;

public sealed class GipTipDetailEditor(
    AppState state,
    CategoryMasterData masterData,
    LocalAutosaveSession autosave)
{
    public BenefitDetailOptions Options { get; } = new(masterData);

    public (Quote Quote, GipTipBenefit Draft) Load(string productCode, CategoryId categoryId)
    {
        var quote = state.ActiveQuote;
        EnsureAllocated(productCode, categoryId, quote);
        var draft = (GipTipBenefit)GetDetail(quote, productCode, categoryId).Copy();
        NormalizeLayers(draft.Initial);
        if (productCode == "GIP") NormalizeLayers(draft.Extended);
        return (quote, draft);
    }

    public bool IsActiveQuote(Quote quote) => ReferenceEquals(quote, state.ActiveQuote);

    public static bool IsEnabled(string value) =>
        Coerce.AsBool(value);

    public IReadOnlyList<Issue> Validate(string productCode, CategoryId categoryId, Quote quote, GipTipBenefit draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        EnsureAllocated(productCode, categoryId, quote);
        return ProductRules.CheckBenefitDetails(productCode, draft, categoryId.Value, masterData);
    }

    public async Task<IReadOnlyList<Issue>> SaveAsync(
        string productCode,
        CategoryId categoryId,
        Quote quote,
        GipTipBenefit draft,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        EnsureAllocated(productCode, categoryId, quote);
        if (draft.Initial.Layers.Count != 4 || productCode == "GIP" && draft.Extended.Layers.Count != 4)
        {
            throw new InvalidOperationException("Each visible period must have four benefit layers.");
        }

        var candidate = (GipTipBenefit)draft.Copy();
        if (productCode == "TIP")
        {
            var current = GetDetail(quote, productCode, categoryId);
            candidate.Extended = current.Extended.Copy();
            candidate.Hcc = current.Hcc with { };
        }

        var issues = Validate(productCode, categoryId, quote, candidate);
        quote.Benefits.SetBenefitDetail(productCode, categoryId, candidate);
        await autosave.SaveAsync(cancellationToken);
        return issues;
    }

    private void EnsureAllocated(string productCode, CategoryId categoryId, Quote quote)
    {
        if (productCode is not ("GIP" or "TIP"))
        {
            throw new ArgumentException("Only GIP and TIP details are supported.", nameof(productCode));
        }

        if (!ReferenceEquals(quote, state.ActiveQuote)
            || state.Categories.Get(categoryId) is null
            || !quote.IsAllocated(productCode, categoryId))
        {
            throw new InvalidOperationException("The selected category is not allocated in the active quote.");
        }
    }

    private static GipTipBenefit GetDetail(Quote quote, string productCode, CategoryId categoryId) =>
        quote.Benefits.GetBenefitDetail(productCode, categoryId) switch
        {
            null => new GipTipBenefit(),
            GipTipBenefit detail => detail,
            _ => throw new InvalidOperationException("The selected benefit detail has an unexpected type.")
        };

    private static void NormalizeLayers(PeriodDef period)
    {
        while (period.Layers.Count < 4) period.Layers.Add(new BenefitLayer());
        if (period.Layers.Count > 4) period.Layers.RemoveRange(4, period.Layers.Count - 4);
    }
}
