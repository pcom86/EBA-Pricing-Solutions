#nullable enable

using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;

namespace TenderTool.Domain.Quotes;

public sealed class QuoteCategoryState
{
    private readonly Dictionary<string, HashSet<CategoryId>> _allocations =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<CategoryId>> _locked =
        new(StringComparer.Ordinal);
    private readonly HashSet<string> _selectedProducts =
        new(StringComparer.Ordinal);

    internal QuoteProductState? ProductState { get; set; }

    public bool IsAllocated(string productCode, CategoryId categoryId) =>
        GetCategories(_allocations, productCode).Contains(categoryId);

    public bool IsLocked(string productCode, CategoryId categoryId) =>
        GetCategories(_locked, productCode).Contains(categoryId);

    public bool IsProductInScope(string productCode) =>
        _selectedProducts.Contains(productCode);

    public IReadOnlyList<string> AllocatedProductCodes =>
        _allocations.Keys.ToArray();

    public IReadOnlySet<CategoryId> AllocatedCategoriesFor(
        string productCode) =>
            new HashSet<CategoryId>(
                GetCategories(_allocations, productCode));

    public IReadOnlySet<CategoryId> LockedCategoriesFor(
        string productCode) =>
            new HashSet<CategoryId>(
                GetCategories(_locked, productCode));

    public void SetAllocated(
        string productCode,
        CategoryId categoryId,
        bool allocated)
    {
        ArgumentNullException.ThrowIfNull(productCode);

        var categories = GetOrAddCategories(_allocations, productCode);
        if (categories.Contains(categoryId) == allocated)
        {
            return;
        }

        if (allocated)
        {
            categories.Add(categoryId);
        }
        else
        {
            categories.Remove(categoryId);
        }

        ReconcileProductScope(productCode);
    }

    public void SetLocked(
        string productCode,
        CategoryId categoryId,
        bool locked)
    {
        ArgumentNullException.ThrowIfNull(productCode);

        var categories = GetOrAddCategories(_locked, productCode);
        if (locked)
        {
            categories.Add(categoryId);
        }
        else
        {
            categories.Remove(categoryId);
        }
    }

    public QuoteCategoryState Copy()
    {
        var copy = new QuoteCategoryState();
        CopyCategories(_allocations, copy._allocations);
        CopyCategories(_locked, copy._locked);
        copy._selectedProducts.UnionWith(_selectedProducts);
        copy.ProductState = ProductState?.Copy();
        return copy;
    }

    internal bool RemoveCategory(CategoryId categoryId)
    {
        var changed = false;

        foreach (var categories in _allocations.Values)
        {
            changed |= categories.Remove(categoryId);
        }

        foreach (var categories in _locked.Values)
        {
            changed |= categories.Remove(categoryId);
        }

        return changed;
    }

    private void ReconcileProductScope(string productCode)
    {
        if (_allocations[productCode].Count > 0)
        {
            _selectedProducts.Add(productCode);
        }
        else
        {
            _selectedProducts.Remove(productCode);
        }
    }

    private static HashSet<CategoryId> GetCategories(
        Dictionary<string, HashSet<CategoryId>> values,
        string productCode) =>
            values.TryGetValue(productCode, out var categories)
                ? categories
                : [];

    private static HashSet<CategoryId> GetOrAddCategories(
        Dictionary<string, HashSet<CategoryId>> values,
        string productCode)
    {
        if (!values.TryGetValue(productCode, out var categories))
        {
            categories = [];
            values.Add(productCode, categories);
        }

        return categories;
    }

    private static void CopyCategories(
        Dictionary<string, HashSet<CategoryId>> source,
        Dictionary<string, HashSet<CategoryId>> destination)
    {
        foreach (var (productCode, categories) in source)
        {
            destination.Add(
                productCode,
                new HashSet<CategoryId>(categories));
        }
    }
}
