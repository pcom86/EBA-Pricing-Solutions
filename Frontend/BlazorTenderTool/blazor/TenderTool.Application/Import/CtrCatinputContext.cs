#nullable enable

using System.Collections.Generic;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Import;

public sealed class CtrCatinputContext
{
    private readonly Dictionary<(string Code, string? Variant), IProductCategoryData?>
        _defaultCache = [];
    private readonly Dictionary<string, IBenefitValue?> _detailCache =
        new(System.StringComparer.Ordinal);

    public CtrCatinputContext(
        Quote quote,
        ProductRegistry products,
        double? proportionMales,
        double? averageAnnualSalary)
    {
        Quote = quote;
        Products = products;
        ProportionMales = proportionMales;
        AverageAnnualSalary = averageAnnualSalary;
        Blocks = CtrFieldValues.BlockMap();
    }

    public Quote Quote { get; }
    public ProductRegistry Products { get; }
    public double? ProportionMales { get; }
    public double? AverageAnnualSalary { get; }
    public IReadOnlyDictionary<int, (string Code, string? Variant)> Blocks { get; }

    public IProductCategoryData? DefaultFor(string code, string? variant) =>
        CtrFieldValues.DefaultBenefit(
            Products,
            code,
            variant,
            _defaultCache);

    public IBenefitValue? DetailFor(
        string code,
        CategoryId categoryId,
        bool active)
    {
        if (active && Quote.Benefits.GetBenefitDetail(code, categoryId) is { } detail)
        {
            return detail;
        }

        if (!_detailCache.TryGetValue(code, out var defaultDetail))
        {
            defaultDetail = BenefitDetailFactory.NewDetail(code);
            _detailCache[code] = defaultDetail;
        }

        return defaultDetail;
    }
}
