#nullable enable

using TenderTool.Domain.Products;

namespace TenderTool.Tests.Products;

public sealed class ProductRegistryTests
{
    private static readonly string[] RegisteredCodes =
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

    [Fact]
    public void RegistryUsesPythonRegistrationOrderAndPreservesProductInstances()
    {
        var products = RegisteredCodes
            .Reverse()
            .Select(code => new TestProduct(code))
            .ToArray();
        var registry = new ProductRegistry(products);

        Assert.Equal(RegisteredCodes, registry.Products.Select(product => product.Code));
        foreach (var product in products)
        {
            Assert.Same(product, registry.Get(product.Code));
        }
    }

    [Fact]
    public void GetUsesExactCodeAndReturnsNullForUnknownCodes()
    {
        var registry = CreateRegistry();

        Assert.Same(registry.Products[0], registry.Get("GLA"));
        Assert.Null(registry.Get("gla"));
        Assert.Null(registry.Get("GLA "));
        Assert.Null(registry.Get("unknown"));
    }

    [Theory]
    [InlineData("gla", "GLA", null)]
    [InlineData("group life assurance", "GLA", null)]
    [InlineData("lsdb", "LSDB", null)]
    [InlineData("standalone lsdb", "LSDB", "standalone")]
    [InlineData("ci", "CI", null)]
    [InlineData("critical illness", "CI", null)]
    [InlineData("standalone ci", "CI", "standalone")]
    [InlineData("spouse - gla", "Spouse - GLA", null)]
    [InlineData("spouse gla", "Spouse - GLA", null)]
    [InlineData("spouses - gla", "Spouse - GLA", null)]
    [InlineData("spouse - lsdb", "Spouse - LSDB", null)]
    [InlineData("spouse lsdb", "Spouse - LSDB", null)]
    [InlineData("spouses - lsdb", "Spouse - LSDB", null)]
    [InlineData("fc", "FC", null)]
    [InlineData("family cover", "FC", null)]
    [InlineData("gip", "GIP", null)]
    [InlineData("group income protection", "GIP", null)]
    [InlineData("tip", "TIP", null)]
    [InlineData("temporary income protection", "TIP", null)]
    [InlineData("terminal illness cover", "Terminal Illness Cover", null)]
    [InlineData("terminal illness", "Terminal Illness Cover", null)]
    [InlineData("accidental death", "Accidental Death", null)]
    [InlineData("accidental disability", "Accidental Disability", null)]
    [InlineData("dismemberment", "Dismemberment", null)]
    [InlineData("spouses & children's income cover", "Spouses & Children's Income Cover", null)]
    [InlineData("s&c income cover", "Spouses & Children's Income Cover", null)]
    [InlineData("s & c income cover", "Spouses & Children's Income Cover", null)]
    [InlineData("educate a child", "Education", "eac")]
    [InlineData("education", "Education", "eac")]
    [InlineData("education guardian", "Education", "guardian")]
    [InlineData("extended family cover", "Extended Family Cover", null)]
    [InlineData("ext fc", "Extended Family Cover", null)]
    public void ResolveRoutesEveryPythonAlias(
        string alias,
        string expectedCode,
        string? expectedVariant)
    {
        var registry = CreateRegistry();

        var (product, variant) = registry.Resolve(alias);

        Assert.Equal(expectedCode, product?.Code);
        Assert.Equal(expectedVariant, variant);
    }

    [Fact]
    public void ResolveNormalizesAliasesButUsesExactCodeFallback()
    {
        var registry = CreateRegistry();

        var (normalizedProduct, normalizedVariant) = registry.Resolve("  EDUCATION GUARDIAN  ");
        var (codeProduct, codeVariant) = registry.Resolve("GLA");
        var (unknownProduct, unknownVariant) = registry.Resolve("unknown ");

        Assert.Equal("Education", normalizedProduct?.Code);
        Assert.Equal("guardian", normalizedVariant);
        Assert.Equal("GLA", codeProduct?.Code);
        Assert.Null(codeVariant);
        Assert.Null(unknownProduct);
        Assert.Null(unknownVariant);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void ResolveReturnsNullPairForFalsyOrUnmatchedNames(string? name)
    {
        var registry = CreateRegistry();

        var (product, variant) = registry.Resolve(name);

        Assert.Null(product);
        Assert.Null(variant);
    }

    [Fact]
    public void RegistryRejectsIncompleteProductRegistrations()
    {
        var products = RegisteredCodes
            .Take(RegisteredCodes.Length - 1)
            .Select(code => new TestProduct(code));

        Assert.Throws<ArgumentException>(() => new ProductRegistry(products));
    }

    private static ProductRegistry CreateRegistry() =>
        new(RegisteredCodes.Select(code => new TestProduct(code)));

    private sealed class TestProduct(string code) : Product
    {
        public override string Code => code;
    }
}
