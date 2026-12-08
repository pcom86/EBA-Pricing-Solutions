#nullable enable

namespace TenderTool.Domain.Products;

public sealed class ProductRegistry
{
    private static readonly IReadOnlyList<string> RegistrationOrder = // standards-allow: HARDCODED_LIST -- canonical product-code registry; contract test vs category_fields in P1.5.product-codes
    [
        "GLA",
        "LSDB",
        "CI",
        "Spouse - GLA",
        "Spouse - LSDB",
        "FC",
        "GIP",
        "TIP",
        "Terminal Illness Cover",
        "Accidental Death",
        "Accidental Disability",
        "Dismemberment",
        "Spouses & Children's Income Cover",
        "Education",
        "Extended Family Cover"
    ];

    private static readonly IReadOnlyDictionary<string, (string Code, string? Variant)> Aliases =
        new Dictionary<string, (string Code, string? Variant)>(StringComparer.Ordinal)
        {
            ["gla"] = ("GLA", null),
            ["group life assurance"] = ("GLA", null),
            ["lsdb"] = ("LSDB", null),
            ["standalone lsdb"] = ("LSDB", LsdbVariants.Standalone),
            ["ci"] = ("CI", null),
            ["critical illness"] = ("CI", null),
            ["standalone ci"] = ("CI", CiVariants.Standalone),
            ["spouse - gla"] = ("Spouse - GLA", null),
            ["spouse gla"] = ("Spouse - GLA", null),
            ["spouses - gla"] = ("Spouse - GLA", null),
            ["spouse - lsdb"] = ("Spouse - LSDB", null),
            ["spouse lsdb"] = ("Spouse - LSDB", null),
            ["spouses - lsdb"] = ("Spouse - LSDB", null),
            ["fc"] = ("FC", null),
            ["family cover"] = ("FC", null),
            ["gip"] = ("GIP", null),
            ["group income protection"] = ("GIP", null),
            ["tip"] = ("TIP", null),
            ["temporary income protection"] = ("TIP", null),
            ["terminal illness cover"] = ("Terminal Illness Cover", null),
            ["terminal illness"] = ("Terminal Illness Cover", null),
            ["accidental death"] = ("Accidental Death", null),
            ["accidental disability"] = ("Accidental Disability", null),
            ["dismemberment"] = ("Dismemberment", null),
            ["spouses & children's income cover"] = ("Spouses & Children's Income Cover", null),
            ["s&c income cover"] = ("Spouses & Children's Income Cover", null),
            ["s & c income cover"] = ("Spouses & Children's Income Cover", null),
            ["educate a child"] = ("Education", EducationVariants.Eac),
            ["education"] = ("Education", EducationVariants.Eac),
            ["education guardian"] = ("Education", EducationVariants.Guardian),
            ["extended family cover"] = ("Extended Family Cover", null),
            ["ext fc"] = ("Extended Family Cover", null)
        };

    private readonly IReadOnlyDictionary<string, Product> _byCode;

    public ProductRegistry(IEnumerable<Product> products)
    {
        ArgumentNullException.ThrowIfNull(products);

        var productsByCode = new Dictionary<string, Product>(StringComparer.Ordinal);
        foreach (var product in products)
        {
            ArgumentNullException.ThrowIfNull(product);
            if (!productsByCode.TryAdd(product.Code, product))
            {
                throw new ArgumentException(
                    $"A product with code '{product.Code}' is registered more than once.",
                    nameof(products));
            }
        }

        if (productsByCode.Count != RegistrationOrder.Count
            || RegistrationOrder.Any(code => !productsByCode.ContainsKey(code)))
        {
            throw new ArgumentException(
                "The registry requires exactly the products exposed by the product package.",
                nameof(products));
        }

        Products = Array.AsReadOnly(
            RegistrationOrder.Select(code => productsByCode[code]).ToArray());
        _byCode = productsByCode;
    }

    public IReadOnlyList<Product> Products { get; }

    public Product? Get(string? code) =>
        code is not null && _byCode.TryGetValue(code, out var product) ? product : null;

    public (Product? Product, string? Variant) Resolve(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return (null, null);
        }

        var key = name.Trim().ToLowerInvariant();
        if (Aliases.TryGetValue(key, out var alias))
        {
            return (Get(alias.Code), alias.Variant);
        }

        return (Get(name), null);
    }
}
