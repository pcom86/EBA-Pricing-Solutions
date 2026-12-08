#nullable enable

using TenderTool.Domain.Categories;

namespace TenderTool.Domain.Quotes;

/// <summary>
/// Minimal typed representation of the benefit structure copied during quote porting.
/// Product-specific benefit types will replace these codes incrementally.
/// </summary>
public sealed record BenefitPortfolio
{
    private readonly HashSet<string> _productCodes;
    private readonly Dictionary<string, Dictionary<CategoryId, IBenefitValue>>
        _benefitCells;
    private readonly Dictionary<string, Dictionary<CategoryId, IBenefitValue>>
        _benefitDetails;

    public BenefitPortfolio(IEnumerable<string>? productCodes = null)
    {
        _productCodes = productCodes is null
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(productCodes, StringComparer.OrdinalIgnoreCase);
        _benefitCells = new Dictionary<
            string,
            Dictionary<CategoryId, IBenefitValue>>(
                StringComparer.OrdinalIgnoreCase);
        _benefitDetails = new Dictionary<
            string,
            Dictionary<CategoryId, IBenefitValue>>(
                StringComparer.OrdinalIgnoreCase);
    }

    private BenefitPortfolio(BenefitPortfolio source)
    {
        _productCodes = new HashSet<string>(
            source._productCodes,
            StringComparer.OrdinalIgnoreCase);
        _benefitCells = CopyValues(source._benefitCells);
        _benefitDetails = CopyValues(source._benefitDetails);
    }

    public IReadOnlySet<string> ProductCodes => _productCodes;

    public void SetBenefitCell(
        string productCode,
        CategoryId categoryId,
        IBenefitValue value) =>
            SetValue(_benefitCells, productCode, categoryId, value);

    public void SetBenefitDetail(
        string productCode,
        CategoryId categoryId,
        IBenefitValue value) =>
            SetValue(_benefitDetails, productCode, categoryId, value);

    public IBenefitValue? GetBenefitCell(
        string productCode,
        CategoryId categoryId) =>
            GetValue(_benefitCells, productCode, categoryId);

    public IBenefitValue? GetBenefitDetail(
        string productCode,
        CategoryId categoryId) =>
            GetValue(_benefitDetails, productCode, categoryId);

    public IReadOnlySet<CategoryId> GetBenefitCellCategoryIds(
        string productCode) =>
            GetCategoryIds(_benefitCells, productCode);

    public IReadOnlySet<CategoryId> GetBenefitDetailCategoryIds(
        string productCode) =>
            GetCategoryIds(_benefitDetails, productCode);

    public BenefitPortfolio Copy() => new(this);

    internal void CopyCategory(string productCode, CategoryId source, CategoryId destination)
    {
        var cell = GetBenefitCell(productCode, source)?.Copy();
        var detail = GetBenefitDetail(productCode, source)?.Copy();
        ReplaceValue(_benefitCells, productCode, destination, cell);
        ReplaceValue(_benefitDetails, productCode, destination, detail);
    }

    internal bool RemoveCategory(CategoryId categoryId)
    {
        var removedCells = RemoveCategory(_benefitCells, categoryId);
        var removedDetails = RemoveCategory(_benefitDetails, categoryId);
        return removedCells || removedDetails;
    }

    private void SetValue(
        Dictionary<string, Dictionary<CategoryId, IBenefitValue>> values,
        string productCode,
        CategoryId categoryId,
        IBenefitValue value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productCode);
        ArgumentNullException.ThrowIfNull(value);

        if (!values.TryGetValue(productCode, out var categories))
        {
            categories = [];
            values.Add(productCode, categories);
        }

        categories[categoryId] = value;
        _productCodes.Add(productCode);
    }

    private void ReplaceValue(
        Dictionary<string, Dictionary<CategoryId, IBenefitValue>> values,
        string productCode,
        CategoryId categoryId,
        IBenefitValue? value)
    {
        if (value is not null)
        {
            SetValue(values, productCode, categoryId, value);
        }
        else if (values.TryGetValue(productCode, out var categories))
        {
            categories.Remove(categoryId);
        }
    }

    private static IBenefitValue? GetValue(
        Dictionary<string, Dictionary<CategoryId, IBenefitValue>> values,
        string productCode,
        CategoryId categoryId) =>
            values.TryGetValue(productCode, out var categories)
                && categories.TryGetValue(categoryId, out var value)
                    ? value
                    : null;

    private static IReadOnlySet<CategoryId> GetCategoryIds(
        Dictionary<string, Dictionary<CategoryId, IBenefitValue>> values,
        string productCode) =>
            values.TryGetValue(productCode, out var categories)
                ? categories.Keys.ToHashSet()
                : new HashSet<CategoryId>();

    private static Dictionary<string, Dictionary<CategoryId, IBenefitValue>>
        CopyValues(
            Dictionary<string, Dictionary<CategoryId, IBenefitValue>> source)
    {
        var copy = new Dictionary<
            string,
            Dictionary<CategoryId, IBenefitValue>>(
                StringComparer.OrdinalIgnoreCase);

        foreach (var (productCode, categories) in source)
        {
            var categoryCopy = new Dictionary<CategoryId, IBenefitValue>();
            foreach (var (categoryId, value) in categories)
            {
                categoryCopy.Add(categoryId, value.Copy());
            }

            copy.Add(productCode, categoryCopy);
        }

        return copy;
    }

    private static bool RemoveCategory(
        Dictionary<string, Dictionary<CategoryId, IBenefitValue>> values,
        CategoryId categoryId)
    {
        var removed = false;
        foreach (var categories in values.Values)
        {
            removed |= categories.Remove(categoryId);
        }

        return removed;
    }
}
