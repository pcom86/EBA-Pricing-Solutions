#nullable enable

using TenderTool.Domain.Categories;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Infrastructure.Persistence;

internal sealed class StateQuoteMapper
{
    private readonly StateProductMapper _productMapper;
    private readonly StateBenefitMapper _benefitMapper = new();
    private readonly StateMemberMapper _memberMapper = new();

    public StateQuoteMapper(ProductRegistry? products)
    {
        Products = products;
        _productMapper = new StateProductMapper(products);
    }

    public ProductRegistry? Products { get; }

    public StateDocument.QuoteDocument ToDocument(Quote quote)
    {
        var productCodes = GetProductCodes(quote);
        return new StateDocument.QuoteDocument
        {
            Name = quote.Name,
            Scheme = StatePersistenceMapper.ToSchemeDocument(quote.Scheme),
            Allocations = MapAssignments(
                quote.CategoryState.AllocatedProductCodes,
                quote.CategoryState.IsAllocated,
                includeEmpty: true),
            Locks = MapAssignments(productCodes, quote.CategoryState.IsLocked),
            SchemeCodes = new Dictionary<string, string>(quote.SchemeCodes, StringComparer.Ordinal),
            PreferredVariants = new Dictionary<string, string?>(
                quote.PreferredVariants,
                StringComparer.Ordinal),
            Selection = quote.Selection is null
                ? null
                : new Dictionary<string, string?>(quote.Selection.State, StringComparer.Ordinal),
            ProductCategories = _productMapper.ToDocuments(quote),
            PremiumRefund = ToDocument(quote.PremiumRefund),
            Benefits = _benefitMapper.ToDocuments(quote.Benefits),
            Members = _memberMapper.ToDocument(quote.Members),
            ClaimsHistories = quote.ClaimsHistories.Select(StateClaimsMapper.ToDocument).ToList()
        };
    }

    public void Restore(Quote quote, StateDocument.QuoteDocument document)
    {
        if (!quote.Rename(document.Name))
        {
            throw new InvalidDataException("state_persistence: saved quote name is invalid.");
        }

        quote.SetScheme(StatePersistenceMapper.ToScheme(document.Scheme));
        RestoreAssignments(document.Allocations, quote.SetAllocated);
        foreach (var assignment in document.Allocations.Where(item => item.CategoryIds.Count == 0))
        {
            quote.Prune(assignment.ProductCode);
        }

        RestoreAssignments(document.Locks, quote.SetLocked);
        CopyEntries(document.SchemeCodes, quote.SchemeCodes);
        CopyEntries(document.PreferredVariants, quote.PreferredVariants);
        RestoreSelection(quote, document.Selection);
        _productMapper.Restore(quote, document.ProductCategories);
        quote.PremiumRefund = ToPremiumRefund(document.PremiumRefund);
        _benefitMapper.Restore(quote.Benefits, document.Benefits);
        _memberMapper.Restore(quote.Members, document.Members);
        quote.ClaimsHistories.Clear();
        quote.ClaimsHistories.AddRange(document.ClaimsHistories.Select(StateClaimsMapper.ToHistory));
    }

    private static StateDocument.PremiumRefundDocument ToDocument(PremiumRefund refund) =>
        new()
        {
            Enabled = refund.Enabled,
            Period = refund.Period,
            PremiumDefinition = refund.PremiumDefinition,
            SharePct = refund.SharePct,
            PctOfPremium = refund.PctOfPremium,
            LossesCarriedForward = refund.LossesCarriedForward,
            ProLoading = refund.ProLoading,
            Applies = new Dictionary<string, bool>(refund.Applies, StringComparer.Ordinal)
        };

    private static PremiumRefund ToPremiumRefund(
        StateDocument.PremiumRefundDocument document) =>
            new()
            {
                Enabled = document.Enabled,
                Period = document.Period,
                PremiumDefinition = document.PremiumDefinition,
                SharePct = document.SharePct,
                PctOfPremium = document.PctOfPremium,
                LossesCarriedForward = document.LossesCarriedForward,
                ProLoading = document.ProLoading,
                Applies = new Dictionary<string, bool>(document.Applies, StringComparer.Ordinal)
            };

    private static List<StateDocument.CategoryAssignmentDocument> MapAssignments(
        IEnumerable<string> productCodes,
        Func<string, CategoryId, bool> contains,
        bool includeEmpty = false)
    {
        var assignments = new List<StateDocument.CategoryAssignmentDocument>();
        foreach (var productCode in productCodes)
        {
            var ids = CategoryIds().Where(id => contains(productCode, id)).ToList();
            if (ids.Count > 0 || includeEmpty)
            {
                assignments.Add(new StateDocument.CategoryAssignmentDocument
                {
                    ProductCode = productCode,
                    CategoryIds = ids.Select(id => id.Value).ToList()
                });
            }
        }

        return assignments;
    }

    private static IEnumerable<CategoryId> CategoryIds() =>
        Enumerable.Range(CategoryId.FirstCode, CategoryId.MaximumCount)
            .Select(value => new CategoryId(value));

    private static void RestoreAssignments(
        IEnumerable<StateDocument.CategoryAssignmentDocument> assignments,
        Action<string, CategoryId, bool> setValue)
    {
        foreach (var assignment in assignments)
        {
            if (assignment.CategoryIds.Count == 0)
            {
                setValue(assignment.ProductCode, new CategoryId(CategoryId.FirstCode), true);
                setValue(assignment.ProductCode, new CategoryId(CategoryId.FirstCode), false);
                continue;
            }

            foreach (var categoryId in assignment.CategoryIds)
            {
                setValue(assignment.ProductCode, new CategoryId(categoryId), true);
            }
        }
    }

    private List<string> GetProductCodes(Quote quote)
    {
        var productCodes = quote.CategoryState.AllocatedProductCodes
            .Concat(quote.SchemeCodes.Keys)
            .Concat(quote.PreferredVariants.Keys)
            .Concat(quote.ProductBenefits.Keys)
            .Concat(quote.Benefits.ProductCodes)
            .ToList();
        if (quote.Selection is not null)
        {
            productCodes.AddRange(quote.Selection.State.Keys);
        }

        if (Products is not null)
        {
            productCodes.AddRange(Products.Products.Select(product => product.Code));
        }

        return productCodes.Distinct(StringComparer.Ordinal).ToList();
    }

    private static void RestoreSelection(
        Quote quote,
        Dictionary<string, string?>? selection)
    {
        if (selection is null)
        {
            return;
        }

        if (quote.Selection is null)
        {
            throw new InvalidDataException(
                "state_persistence: product selection cannot be restored without a product registry.");
        }

        quote.Selection.State.Clear();
        CopyEntries(selection, quote.Selection.State);
    }

    private static void CopyEntries<T>(
        IEnumerable<KeyValuePair<string, T>> source,
        IDictionary<string, T> destination)
    {
        foreach (var (key, value) in source)
        {
            destination.Add(key, value);
        }
    }
}
