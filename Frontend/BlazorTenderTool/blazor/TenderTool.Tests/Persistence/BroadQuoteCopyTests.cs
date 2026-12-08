#nullable enable

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class BroadQuoteCopyTests
{
    [Fact]
    public async Task DuplicateAndPortCopyBroadStateAndBranchLineage()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(registry);
        var category = state.AddCategory("Shared synthetic category")!.Id;
        var source = state.ActiveQuote;
        Final4StateRoundTripTests.Populate(source, registry, category, 1);
        source.SetLocked("GLA", category, true);
        source.SchemeCodes["GLA"] = "synthetic-code";
        var lsdb = registry.Get("LSDB")!;
        source.SetVariant("LSDB", lsdb.Variants.Last().Key);

        var duplicate = state.DuplicateActiveQuote();
        AssertBenefitAndMemberCopy(source, duplicate, registry, category);
        Assert.Equal(JsonSerializer.Serialize(source.Scheme), JsonSerializer.Serialize(duplicate.Scheme));
        Assert.Equal(source.Members.Lineage!.QuoteDatasetId, duplicate.Members.Lineage!.DerivedFromDatasetId);
        Assert.NotEqual(source.Members.Lineage.QuoteDatasetId, duplicate.Members.Lineage.QuoteDatasetId);
        Assert.NotEqual(source.Name, duplicate.Name);

        duplicate.SetScheme(duplicate.Scheme with
        {
            Details = duplicate.Scheme.Details with { SchemeName = "Active port scheme" }
        });
        var port = state.AddQuotePorted(source, source);
        AssertBenefitAndMemberCopy(source, port, registry, category);
        Assert.Equal("Active port scheme", port.Scheme.Details.SchemeName);
        Assert.Equal(source.Members.Lineage.QuoteDatasetId, port.Members.Lineage!.DerivedFromDatasetId);
        Assert.NotEqual(source.Name, port.Name);
        Assert.Single(state.Categories.Items);

        var empty = state.AddQuotePorted(null, null);
        Assert.Empty(empty.ProductBenefits);
        Assert.Empty(empty.Members.MemberSheetNames);
        Assert.Equal("Active port scheme", empty.Scheme.Details.SchemeName);

        var persistence = new StatePersistence(registry);
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        AssertBenefitAndMemberCopy(restored.Quotes[0], restored.Quotes[1], registry, category);
        AssertBenefitAndMemberCopy(restored.Quotes[0], restored.Quotes[2], registry, category);
        Assert.Equal(restored.Quotes[0].Members.Lineage!.QuoteDatasetId,
            restored.Quotes[2].Members.Lineage!.DerivedFromDatasetId);
    }

    [Fact]
    public async Task PortUsesIndependentBenefitMemberAndActiveSchemeSources()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(registry);
        var benefitCategory = state.AddCategory("Benefit category")!.Id;
        var memberCategory = state.AddCategory("Member category")!.Id;
        var benefitSource = state.ActiveQuote;
        Final4StateRoundTripTests.Populate(benefitSource, registry, benefitCategory, 1);
        var memberSource = state.AddQuote();
        Final4StateRoundTripTests.Populate(memberSource, registry, memberCategory, 2);
        var schemeSource = state.AddQuote();
        schemeSource.SetScheme(memberSource.Scheme with
        {
            Details = memberSource.Scheme.Details with { SchemeName = "Third active scheme" }
        });

        var port = state.AddQuotePorted(benefitSource, memberSource);
        AssertBenefitCopy(benefitSource, port, registry, benefitCategory);
        AssertMembersCopy(memberSource, port);
        Assert.Equal(JsonSerializer.Serialize(schemeSource.Scheme), JsonSerializer.Serialize(port.Scheme));
        Assert.Equal(memberSource.Members.Lineage!.QuoteDatasetId, port.Members.Lineage!.DerivedFromDatasetId);
        Assert.Equal(["Benefit category", "Member category"], state.Categories.Items.Select(c => c.Name));

        var persistence = new StatePersistence(registry);
        var reopened = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        AssertBenefitCopy(reopened.Quotes[0], reopened.Quotes[3], registry, benefitCategory);
        AssertMembersCopy(reopened.Quotes[1], reopened.Quotes[3]);
        Assert.Equal(JsonSerializer.Serialize(reopened.Quotes[2].Scheme),
            JsonSerializer.Serialize(reopened.Quotes[3].Scheme));
    }

    private static void AssertBenefitAndMemberCopy(
        Quote source, Quote copy, ProductRegistry registry, CategoryId category)
    {
        AssertBenefitCopy(source, copy, registry, category);
        AssertMembersCopy(source, copy);
    }

    private static void AssertMembersCopy(Quote source, Quote copy)
    {
        Assert.Equal(source.Members.MemberSheetNames, copy.Members.MemberSheetNames);
        foreach (var sheet in source.Members.MemberSheetNames)
        {
            Assert.Equal(JsonSerializer.Serialize(source.Members.GetSheetRows(sheet)),
                JsonSerializer.Serialize(copy.Members.GetSheetRows(sheet)));
            Assert.NotSame(source.Members.GetSheetRows(sheet)[0], copy.Members.GetSheetRows(sheet)[0]);
        }
    }

    private static void AssertBenefitCopy(Quote source, Quote copy, ProductRegistry registry, CategoryId category)
    {
        Assert.Equal(JsonSerializer.Serialize(source.PremiumRefund), JsonSerializer.Serialize(copy.PremiumRefund));
        Assert.Equal(source.SchemeCodes, copy.SchemeCodes);
        Assert.Equal(source.PreferredVariants, copy.PreferredVariants);
        Assert.Equal(source.Selection!.State, copy.Selection!.State);
        foreach (var product in registry.Products)
        {
            Assert.Equal(source.IsAllocated(product.Code, category), copy.IsAllocated(product.Code, category));
            Assert.Equal(source.IsLocked(product.Code, category), copy.IsLocked(product.Code, category));
            var before = source.Benefit(product.Code, category);
            var after = copy.Benefit(product.Code, category);
            Assert.NotNull(before);
            Assert.NotNull(after);
            Assert.NotSame(before, after);
            Assert.Equal(JsonSerializer.Serialize(before, before.GetType()),
                JsonSerializer.Serialize(after, after.GetType()));
            var detail = source.Benefits.GetBenefitDetail(product.Code, category);
            var copied = copy.Benefits.GetBenefitDetail(product.Code, category);
            Assert.Equal(detail is null, copied is null);
            if (detail is not null && copied is not null)
            {
                Assert.NotSame(detail, copied);
                Assert.Equal(JsonSerializer.Serialize(detail, detail.GetType()),
                    JsonSerializer.Serialize(copied, copied.GetType()));
            }
        }
    }
}
