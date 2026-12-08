#nullable enable

using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Tests.Core;

public sealed class QuoteTests
{
    private static readonly string[] ProductCodes =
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
    public void AllocationControlsScopeAndUsesPreferredVariantForNewBenefit()
    {
        var quote = new Quote("Quote", products: CreateRegistry());
        var category = new CategoryId(1000);

        quote.SetVariant("LSDB", "accelerator");
        quote.SetAllocated("LSDB", category, true);

        Assert.True(quote.IsProductInScope("LSDB"));
        Assert.Equal("accelerator", quote.VariantOf("LSDB"));
        Assert.Equal("accelerator", quote.Selection?.Variant("LSDB"));
        Assert.Equal("accelerator", quote.Benefit("LSDB", category)?.Variant);

        quote.SetAllocated("LSDB", category, false);

        Assert.False(quote.IsProductInScope("LSDB"));
        Assert.False(quote.Selection?.IsOn("LSDB"));
        Assert.NotNull(quote.Benefit("LSDB", category));
    }

    [Fact]
    public void VariantChangesUpdateAllocatedBenefitsAndSyncDoesNotReplaceValues()
    {
        var quote = new Quote("Quote", products: CreateRegistry());
        var category = new CategoryId(1000);
        quote.SetAllocated("LSDB", category, true);

        var benefit = Assert.IsType<TestCategory>(quote.Benefit("LSDB", category));
        benefit.CategoryName = "Existing";
        quote.SetVariant("LSDB", "accelerator");
        quote.Sync("LSDB");

        Assert.Same(benefit, quote.Benefit("LSDB", category));
        Assert.Equal("Existing", benefit.CategoryName);
        Assert.Equal("accelerator", benefit.Variant);
        Assert.Equal("accelerator", quote.VariantOf("LSDB"));

        quote.SetAllocated("LSDB", category, false);
        quote.Prune("LSDB");

        Assert.Null(quote.Benefit("LSDB", category));
    }

    [Fact]
    public void VariantChangeIsQuoteSpecificAndPreservesAllocationAndLockFlags()
    {
        var products = CreateRegistry();
        var first = new Quote("First", products: products);
        var second = new Quote("Second", products: products);
        var category = new CategoryId(1000);
        var otherCategory = new CategoryId(1001);
        first.SetAllocated("LSDB", category, true);
        first.SetLocked("LSDB", category, true);
        second.SetAllocated("LSDB", otherCategory, true);

        first.SetVariant("LSDB", "accelerator");

        Assert.Equal("accelerator", first.VariantOf("LSDB"));
        Assert.Equal("accelerator", first.Selection?.Variant("LSDB"));
        Assert.Equal("accelerator", first.Benefit("LSDB", category)?.Variant);
        Assert.Equal("standalone", second.VariantOf("LSDB"));
        Assert.Equal("standalone", second.Benefit("LSDB", otherCategory)?.Variant);
        Assert.True(first.IsAllocated("LSDB", category));
        Assert.True(first.IsLocked("LSDB", category));
        Assert.False(first.IsAllocated("LSDB", otherCategory));
        Assert.True(second.IsAllocated("LSDB", otherCategory));
        Assert.False(second.IsAllocated("LSDB", category));
    }

    [Fact]
    public void DropCategoryRemovesItsAllocationLockAndProductBenefit()
    {
        var quote = new Quote("Quote", products: CreateRegistry());
        var category = new CategoryId(1000);
        quote.SetAllocated("GLA", category, true);
        quote.SetLocked("GLA", category, true);

        var removed = quote.DropCategory(category);

        Assert.True(removed);
        Assert.False(quote.IsAllocated("GLA", category));
        Assert.False(quote.IsLocked("GLA", category));
        Assert.Null(quote.Benefit("GLA", category));
    }

    [Fact]
    public void QuoteStoresSchemeCodesAndPreferredVariantsByProduct()
    {
        var quote = new Quote("Quote", products: CreateRegistry());
        quote.SchemeCodes["GLA"] = "G1";
        quote.SetVariant("LSDB", "accelerator");

        Assert.Equal("G1", quote.SchemeCodes["GLA"]);
        Assert.Equal("accelerator", quote.PreferredVariants["LSDB"]);
        Assert.Equal("accelerator", quote.VariantOf("LSDB"));
    }

    [Fact]
    public void DuplicateBranchesLineageAndCopiesPremiumRefundIndependently()
    {
        var tender = new TenderState();
        var source = tender.ActiveQuote;
        source.Members.Lineage = MemberLineage.NewQuoteLineage();
        source.PremiumRefund.Enabled = true;
        source.PremiumRefund.Applies["GLA"] = true;

        var duplicate = tender.DuplicateActiveQuote();

        Assert.NotSame(source.Members, duplicate.Members);
        Assert.NotSame(source.PremiumRefund, duplicate.PremiumRefund);
        Assert.NotSame(
            source.PremiumRefund.Applies,
            duplicate.PremiumRefund.Applies);
        Assert.Equal(
            source.Members.Lineage.SourceDatasetId,
            duplicate.Members.Lineage?.SourceDatasetId);
        Assert.Equal(
            source.Members.Lineage.QuoteDatasetId,
            duplicate.Members.Lineage?.DerivedFromDatasetId);
        Assert.NotEqual(
            source.Members.Lineage.QuoteDatasetId,
            duplicate.Members.Lineage?.QuoteDatasetId);

        duplicate.PremiumRefund.Applies["GLA"] = false;
        Assert.True(source.PremiumRefund.Applies["GLA"]);
    }

    [Fact]
    public void DuplicatePreservesSelectedVariantAndCopiesProductBenefitsIndependently()
    {
        var quote = new Quote("Source", products: CreateRegistry());
        var category = new CategoryId(1000);
        quote.SetVariant("LSDB", "accelerator");
        quote.SetAllocated("LSDB", category, true);
        var sourceBenefit = Assert.IsType<TestCategory>(
            quote.Benefit("LSDB", category));
        sourceBenefit.CategoryName = "Existing";

        var duplicate = quote.DuplicateAs("Copy");

        var copiedBenefit = Assert.IsType<TestCategory>(
            duplicate.Benefit("LSDB", category));
        Assert.NotSame(sourceBenefit, copiedBenefit);
        Assert.Equal("Existing", copiedBenefit.CategoryName);
        Assert.Equal("accelerator", duplicate.VariantOf("LSDB"));
        Assert.Equal("accelerator", duplicate.Selection?.Variant("LSDB"));
        copiedBenefit.CategoryName = "Changed";
        Assert.Equal("Existing", sourceBenefit.CategoryName);
    }

    [Fact]
    public void PortedQuoteCopiesBenefitsAndMembersFromIndependentSources()
    {
        var state = new TenderState();
        var benefitSource = new Quote(
            "Benefits",
            benefits: new BenefitPortfolio(["GLA"]),
            products: CreateRegistry());
        var memberSource = new Quote(
            "Members",
            members: new MemberCensus(["member-1"]));
        var category = new CategoryId(1000);
        benefitSource.SchemeCodes["GLA"] = "G1";
        benefitSource.SetVariant("LSDB", "accelerator");
        benefitSource.SetAllocated("GLA", category, true);
        benefitSource.SetAllocated("LSDB", category, true);
        var sourceProductBenefit = benefitSource.Benefit("LSDB", category);

        var ported = state.AddPortedQuote(
            benefitsFrom: benefitSource,
            membersFrom: memberSource);

        Assert.Contains("GLA", ported.Benefits.ProductCodes);
        Assert.Equal(["member-1"], ported.Members.MemberReferences);
        Assert.NotSame(benefitSource.Benefits, ported.Benefits);
        Assert.NotSame(memberSource.Members, ported.Members);
        Assert.True(ported.IsAllocated("GLA", category));
        Assert.Equal("G1", ported.SchemeCodes["GLA"]);
        Assert.Equal("accelerator", ported.VariantOf("LSDB"));
        Assert.NotSame(sourceProductBenefit, ported.Benefit("LSDB", category));
    }

    private static ProductRegistry CreateRegistry() =>
        new(ProductCodes.Select(code => new TestProduct(
            code,
            code == "LSDB"
                ? [new("standalone", "Standalone"), new("accelerator", "Accelerator")]
                : [])));

    private sealed class TestProduct(
        string code,
        IReadOnlyList<Variant> variants) : Product
    {
        public override string Code => code;

        public override string Name => code;

        public override IReadOnlyList<Variant> Variants => variants;

        public override IProductCategoryData New() =>
            new TestCategory(variants.Count != 0);
    }

    private sealed class TestCategory(bool hasVariantField) : IProductRuleCategory
    {
        public string CategoryName { get; set; } = "";

        public bool HasVariantField => hasVariantField;

        public string? Variant { get; set; }

        public bool HasField(string key) =>
            string.Equals(key, "category_name", StringComparison.Ordinal);

        public void SetFieldValue(string key, ProductFieldValue? value)
        {
            if (HasField(key))
            {
                CategoryName = value?.TextValue ?? "";
            }
        }

        public bool TryGetFieldValue(string key, out ProductFieldValue? value)
        {
            if (HasField(key))
            {
                value = ProductFieldValue.FromText(CategoryName);
                return true;
            }

            value = null;
            return false;
        }
    }
}
