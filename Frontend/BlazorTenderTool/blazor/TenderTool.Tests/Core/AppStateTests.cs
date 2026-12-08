#nullable enable

using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Schemes;

namespace TenderTool.Tests.Core;

public sealed class AppStateTests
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
    public void InitialStateProxiesSchemeAndRejectsInvalidActiveIndices()
    {
        var state = new AppState(CreateRegistry());
        var scheme = new Scheme
        {
            Details = new SchemeDetails { SchemeName = "Initial" }
        };
        state.Scheme = scheme;
        state.Summary["assumptions_applied"] = true;

        Assert.Single(state.Quotes);
        Assert.Equal("Quote 1", state.ActiveQuote.Name);
        Assert.Same(scheme, state.Scheme);
        Assert.True(state.Summary["assumptions_applied"]!.GetValue<bool>());

        state.AddQuote();
        state.SetActive(0);
        var active = state.ActiveQuote;
        Assert.Equal("Initial", state.Scheme.Details.SchemeName);
        state.SetActive(99);
        Assert.Same(active, state.ActiveQuote);
    }

    [Fact]
    public void AddQuoteCopiesActiveSchemeAndHonorsMaximum()
    {
        var state = new AppState(CreateRegistry());
        state.Scheme = new Scheme
        {
            Details = new SchemeDetails { SchemeName = "Renewal" }
        };

        var second = state.AddQuote();

        Assert.Equal("Quote 2", second.Name);
        Assert.NotSame(state.Quotes[0].Scheme, second.Scheme);
        Assert.Equal("Renewal", second.Scheme.Details.SchemeName);
        second.SetScheme(new Scheme());
        Assert.Equal("Renewal", state.Quotes[0].Scheme.Details.SchemeName);

        while (state.CanAddQuote)
        {
            state.AddQuote();
        }

        var active = state.ActiveQuote;
        Assert.Same(active, state.AddQuote());
        Assert.Equal(TenderState.MaxQuotes, state.Quotes.Count);
    }

    [Fact]
    public void DuplicateAndPortCopyTheirSourcesIndependently()
    {
        var state = new AppState(CreateRegistry());
        var source = state.ActiveQuote;
        source.SchemeCodes["GLA"] = "G1";
        source.SetAllocated("GLA", new CategoryId(1000), true);
        source.PremiumRefund.Enabled = true;
        source.PremiumRefund.Applies["GLA"] = true;
        source.Members.Lineage = MemberLineage.NewQuoteLineage();

        var duplicate = state.DuplicateActiveQuote();

        Assert.Equal("Quote 2", duplicate.Name);
        Assert.Equal("G1", duplicate.SchemeCodes["GLA"]);
        Assert.NotSame(source.CategoryState, duplicate.CategoryState);
        Assert.NotSame(source.PremiumRefund, duplicate.PremiumRefund);
        Assert.NotSame(source.Members, duplicate.Members);
        Assert.Equal(
            source.Members.Lineage.QuoteDatasetId,
            duplicate.Members.Lineage?.DerivedFromDatasetId);

        var memberSource = new Quote(
            "Members",
            members: new MemberCensus(["member-1"]));
        var ported = state.AddQuotePorted(source, memberSource);

        Assert.Equal("Quote 3", ported.Name);
        Assert.Equal("G1", ported.SchemeCodes["GLA"]);
        Assert.Equal(["member-1"], ported.Members.MemberReferences);
        Assert.NotSame(source.Benefits, ported.Benefits);
        Assert.NotSame(memberSource.Members, ported.Members);
        Assert.Equal(
            memberSource.Members.Lineage?.QuoteDatasetId,
            ported.Members.Lineage?.DerivedFromDatasetId);
    }

    [Fact]
    public void CategoryChangesPropagateAndCategoryCountIsClamped()
    {
        var state = new AppState(CreateRegistry());
        var first = state.AddCategory("A")!;
        var secondQuote = state.AddQuote();
        var second = state.AddCategory("B")!;
        state.Quotes[0].SetAllocated("GLA", first.Id, true);
        secondQuote.SetAllocated("GLA", second.Id, true);

        Assert.Equal(2, state.Categories.Count);
        Assert.True(state.RemoveCategory(first.Id.Value));
        Assert.False(state.Quotes[0].IsAllocated("GLA", first.Id));
        Assert.Null(state.Quotes[0].Benefit("GLA", first.Id));
        Assert.True(secondQuote.IsAllocated("GLA", second.Id));

        state.RenameCategory(second.Id.Value, "Renamed");
        Assert.Equal("Renamed", state.Categories.NameOf(second.Id));

        state.SetCategoryCount(CategoryId.MaximumCount + 3);
        Assert.Equal(CategoryId.MaximumCount, state.Categories.Count);
        state.SetCategoryCount(-2);
        Assert.Empty(state.Categories.Items);
        Assert.False(state.RemoveCategory(CategoryId.FirstCode));
    }

    private static ProductRegistry CreateRegistry() =>
        new(ProductCodes.Select(code => new TestProduct(code)));

    private sealed class TestProduct(string code) : Product
    {
        public override string Code => code;

        public override IProductCategoryData New() => new TestCategory();
    }

    private sealed class TestCategory : IProductRuleCategory
    {
        public string CategoryName { get; set; } = "";

        public bool HasVariantField => false;

        public string? Variant { get; set; }

        public bool HasField(string key) => key == "category_name";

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
