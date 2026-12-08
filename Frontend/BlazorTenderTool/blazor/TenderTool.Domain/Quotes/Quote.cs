#nullable enable

using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Claims;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;

namespace TenderTool.Domain.Quotes;

public sealed class Quote : IProductAvailabilityState
{
    private readonly QuoteProductState _productState;

    public Quote(
        string name,
        Scheme? scheme = null,
        BenefitPortfolio? benefits = null,
        MemberCensus? members = null,
        QuoteCategoryState? categoryState = null,
        ProductRegistry? products = null,
        PremiumRefund? premiumRefund = null)
    {
        Rename(name);
        Scheme = scheme ?? Scheme.Empty;
        Benefits = benefits ?? new BenefitPortfolio();
        Members = members ?? new MemberCensus();
        CategoryState = categoryState?.Copy()
            ?? new QuoteCategoryState();
        _productState = products is null
            ? CategoryState.ProductState ?? new QuoteProductState(null)
            : new QuoteProductState(products);
        if (premiumRefund is not null)
        {
            _productState.PremiumRefund = premiumRefund;
        }

        CategoryState.ProductState = _productState;

        if (_productState.Selection is { } selection)
        {
            foreach (var productCode in CategoryState.AllocatedProductCodes)
            {
                if (CategoryState.IsProductInScope(productCode))
                {
                    selection.TurnOn(productCode, VariantOf(productCode));
                }
            }
        }
    }

    public string Name { get; private set; } = string.Empty;

    public Scheme Scheme { get; private set; }

    public BenefitPortfolio Benefits { get; private set; }

    public MemberCensus Members { get; private set; }

    public List<ClaimsProductHistory> ClaimsHistories { get; } = [];

    public QuoteCategoryState CategoryState { get; }

    public Dictionary<string, string> SchemeCodes => _productState.SchemeCodes;

    public Dictionary<string, string?> PreferredVariants =>
        _productState.PreferredVariants;

    public Dictionary<string, Dictionary<CategoryId, IProductCategoryData>> ProductBenefits =>
        _productState.Benefits;

    public Selection? Selection => _productState.Selection;

    public PremiumRefund PremiumRefund
    {
        get => _productState.PremiumRefund;
        set => _productState.PremiumRefund = value;
    }

    public void SetScheme(Scheme scheme)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        Scheme = scheme;
    }

    public void SetMembers(MemberCensus members)
    {
        ArgumentNullException.ThrowIfNull(members);
        Members = members;
    }

    public void SetAllocated(
        string productCode,
        CategoryId categoryId,
        bool allocated)
    {
        var wasAllocated = CategoryState.IsAllocated(productCode, categoryId);
        if (wasAllocated == allocated)
        {
            return;
        }

        CategoryState.SetAllocated(productCode, categoryId, allocated);

        if (allocated)
        {
            Selection?.TurnOn(productCode, VariantOf(productCode));
            Sync(productCode);
        }
        else if (!CategoryState.IsProductInScope(productCode))
        {
            Selection?.TurnOff(productCode);
        }
    }

    public bool IsAllocated(
        string productCode,
        CategoryId categoryId) =>
            CategoryState.IsAllocated(productCode, categoryId);

    public void SetLocked(
        string productCode,
        CategoryId categoryId,
        bool locked) =>
            CategoryState.SetLocked(
                productCode,
                categoryId,
                locked);

    public bool IsLocked(
        string productCode,
        CategoryId categoryId) =>
            CategoryState.IsLocked(productCode, categoryId);

    public bool IsProductInScope(string productCode) =>
        CategoryState.IsProductInScope(productCode);

    public bool HasAllocatedCategories(string? productCode) =>
        productCode is not null
        && CategoryState.IsProductInScope(productCode);

    public string? VariantOf(string productCode)
    {
        var product = _productState.Products?.Get(productCode);
        var defaultVariant = product?.DefaultVariant();

        if (Selection?.IsOn(productCode) == true)
        {
            var selectedVariant = Selection.Variant(productCode);
            if (!string.IsNullOrEmpty(selectedVariant))
            {
                return selectedVariant;
            }
        }

        if (_productState.PreferredVariants.TryGetValue(productCode, out var preferred)
            && !string.IsNullOrEmpty(preferred))
        {
            return preferred;
        }

        return defaultVariant;
    }

    public void SetVariant(string productCode, string? variantKey)
    {
        _productState.PreferredVariants[productCode] = variantKey;
        if (Selection?.IsOn(productCode) == true)
        {
            Selection.TurnOn(productCode, variantKey);
        }

        if (!_productState.Benefits.TryGetValue(productCode, out var benefits))
        {
            return;
        }

        foreach (var benefit in benefits.Values)
        {
            if (benefit.HasVariantField)
            {
                benefit.Variant = variantKey;
            }
        }
    }

    public IProductCategoryData? Benefit(
        string productCode,
        CategoryId categoryId) =>
            _productState.Benefits.TryGetValue(productCode, out var benefits)
                && benefits.TryGetValue(categoryId, out var benefit)
                    ? benefit
                    : null;

    public void SetBenefit(
        string productCode,
        CategoryId categoryId,
        IProductCategoryData benefit)
    {
        ArgumentNullException.ThrowIfNull(productCode);
        ArgumentNullException.ThrowIfNull(benefit);
        if (!_productState.Benefits.TryGetValue(productCode, out var benefits))
        {
            benefits = [];
            _productState.Benefits.Add(productCode, benefits);
        }

        benefits[categoryId] = benefit;
    }

    public void CopyBenefitCategory(
        string productCode,
        CategoryId source,
        CategoryId destination,
        CategorySet categories)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productCode);
        ArgumentNullException.ThrowIfNull(categories);
        if (categories.Get(source) is null || !IsAllocated(productCode, source))
        {
            throw new InvalidOperationException($"Source category {source.Value} is not allocated to {productCode}.");
        }

        if (categories.Get(destination) is null || !IsAllocated(productCode, destination))
        {
            throw new InvalidOperationException($"Destination category {destination.Value} is not allocated to {productCode}.");
        }

        if (source == destination)
        {
            throw new InvalidOperationException("Source and destination categories must differ.");
        }

        var sourceBenefit = Benefit(productCode, source)
            ?? throw new InvalidOperationException($"Source category {source.Value} has no {productCode} benefit object.");
        var product = _productState.Products?.Get(productCode)
            ?? throw new InvalidOperationException($"Cannot copy category data for unregistered product '{productCode}'.");
        var copy = QuoteProductState.CopyBenefit(product, sourceBenefit);
        QuoteProductState.PreserveDestinationName(copy, Benefit(productCode, destination), categories.NameOf(destination));
        Benefits.CopyCategory(productCode, source, destination);
        SetBenefit(productCode, destination, copy);
    }
    public void Sync(string? productCode = null)
    {
        if (_productState.Products is not { } products)
        {
            return;
        }

        var productCodes = productCode is null
            ? CategoryState.AllocatedProductCodes
            : [productCode];
        foreach (var code in productCodes)
        {
            var product = products.Get(code);
            if (product is null || !CategoryState.IsProductInScope(code))
            {
                continue;
            }

            var variant = VariantOf(code);
            foreach (var categoryId in CategoryState.AllocatedCategoriesFor(code))
            {
                if (Benefit(code, categoryId) is null)
                {
                    SetBenefit(code, categoryId, product.NewFor(variant));
                }
            }
        }
    }

    public void Prune(string? productCode = null)
    {
        var productCodes = productCode is null
            ? _productState.Benefits.Keys.ToArray()
            : [productCode];
        foreach (var code in productCodes)
        {
            if (!_productState.Benefits.TryGetValue(code, out var benefits))
            {
                continue;
            }

            var allocated = CategoryState.AllocatedCategoriesFor(code);
            foreach (var categoryId in benefits.Keys.ToArray())
            {
                if (!allocated.Contains(categoryId))
                {
                    benefits.Remove(categoryId);
                }
            }
        }
    }

    public bool DropCategory(CategoryId categoryId) =>
        RemoveCategory(categoryId);

    public bool Rename(string name)
    {
        var cleaned = name?.Trim();

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return false;
        }

        Name = cleaned;
        return true;
    }

    internal Quote Duplicate(string newName)
    {
        Members.Lineage = MemberLineage.EnsureQuoteLineage(Members.Lineage);
        var members = Members.Copy();
        members.Lineage = MemberLineage.BranchQuoteLineage(Members.Lineage);

        var duplicate = new Quote(
            newName,
            Scheme.Copy(),
            Benefits.Copy(),
            members,
            CategoryState);

        duplicate.ClaimsHistories.AddRange(ClaimsHistories.Select(history => history.Copy()));
        return duplicate;
    }

    public Quote DuplicateAs(string newName) =>
        Duplicate(newName);

    internal bool RemoveCategory(CategoryId categoryId)
    {
        var removedCategoryState = CategoryState.RemoveCategory(categoryId);
        var removedBenefits = Benefits.RemoveCategory(categoryId);

        foreach (var benefits in _productState.Benefits.Values)
        {
            benefits.Remove(categoryId);
        }

        return removedCategoryState || removedBenefits;
    }

}
