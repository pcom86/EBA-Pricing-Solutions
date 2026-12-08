#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Quotes;

public sealed class QuoteTests
{
    [Fact]
    public async Task CopyRejectsInvalidRequestsWithoutChangingDestination()
    {
        using var provider = await CreateProviderAsync();
        var quote = new Quote("Synthetic", products: provider.GetRequiredService<ProductRegistry>());
        var categories = new CategorySet();
        var first = categories.Add("First")!.Id;
        var second = categories.Add("Second")!.Id;
        quote.SetAllocated("GLA", first, true);
        var original = new GlaCategory { CategoryName = "Destination", BenefitMultiple = 7m };
        quote.SetBenefit("GLA", second, original);
        Assert.Throws<InvalidOperationException>(() => quote.CopyBenefitCategory("GLA", first, second, categories));
        quote.SetAllocated("GLA", second, true);
        Assert.Throws<InvalidOperationException>(() => quote.CopyBenefitCategory("GLA", first, first, categories));
        quote.ProductBenefits["GLA"].Remove(first);
        Assert.Throws<InvalidOperationException>(() => quote.CopyBenefitCategory("GLA", first, second, categories));
        Assert.Same(original, quote.Benefit("GLA", second));
        Assert.Equal(7m, original.BenefitMultiple);
    }

    [Fact]
    public async Task CopyFailureDuringDetailCloningDoesNotPartiallyMutateDestination()
    {
        using var provider = await CreateProviderAsync();
        var quote = new Quote("Synthetic", products: provider.GetRequiredService<ProductRegistry>());
        var categories = new CategorySet();
        var first = categories.Add("First")!.Id;
        var second = categories.Add("Second")!.Id;
        quote.SetAllocated("GLA", first, true);
        quote.SetAllocated("GLA", second, true);
        var destination = quote.Benefit("GLA", second);
        var destinationCell = new MutableCell { Values = [7] };
        quote.Benefits.SetBenefitCell("GLA", second, destinationCell);
        quote.Benefits.SetBenefitCell("GLA", first, new MutableCell { Values = [5] });
        quote.Benefits.SetBenefitDetail("GLA", first, new FailingCopy());
        Assert.Throws<InvalidOperationException>(() => quote.CopyBenefitCategory("GLA", first, second, categories));
        Assert.Same(destination, quote.Benefit("GLA", second));
        Assert.Same(destinationCell, quote.Benefits.GetBenefitCell("GLA", second));
    }

    [Fact]
    public async Task CopyRetainsDestinationNameLocksAndVariantFields()
    {
        using var provider = await CreateProviderAsync();
        var quote = new Quote("Synthetic", products: provider.GetRequiredService<ProductRegistry>());
        var categories = new CategorySet();
        var first = categories.Add("First")!.Id;
        var second = categories.Add("Shared destination")!.Id;
        quote.SetVariant("LSDB", "accelerator");
        quote.SetAllocated("LSDB", first, true);
        quote.SetAllocated("LSDB", second, true);
        quote.SetLocked("LSDB", second, true);
        var source = Assert.IsType<LsdbCategory>(quote.Benefit("LSDB", first));
        var destination = Assert.IsType<LsdbCategory>(quote.Benefit("LSDB", second));
        source.CategoryName = "Source";
        source.BenefitMultiple = 4m;
        source.NraText = "Custom";
        destination.CategoryName = "Destination override";
        quote.CopyBenefitCategory("LSDB", first, second, categories);
        var copied = Assert.IsType<LsdbCategory>(quote.Benefit("LSDB", second));
        Assert.NotSame(source, copied);
        Assert.Equal("Destination override", copied.CategoryName);
        Assert.Equal(4m, copied.BenefitMultiple);
        Assert.Equal("Custom", copied.NraText);
        Assert.Equal(source.Variant, copied.Variant);
        Assert.True(quote.IsAllocated("LSDB", first));
        Assert.True(quote.IsAllocated("LSDB", second));
        Assert.True(quote.IsLocked("LSDB", second));
        copied.BenefitMultiple = 8m;
        Assert.Equal(4m, source.BenefitMultiple);
        destination = copied;
        destination.CategoryName = "";
        quote.CopyBenefitCategory("LSDB", first, second, categories);
        Assert.Equal("Shared destination", Assert.IsType<LsdbCategory>(quote.Benefit("LSDB", second)).CategoryName);
    }

    [Theory]
    [InlineData("GIP")]
    [InlineData("Extended Family Cover")]
    [InlineData("GLA")]
    public async Task CopyDeepCopiesDetailsAndCellsAndLeavesOtherStateUntouched(string product)
    {
        using var provider = await CreateProviderAsync();
        var quote = new Quote("Synthetic", products: provider.GetRequiredService<ProductRegistry>());
        var categories = new CategorySet();
        var first = categories.Add("First")!.Id;
        var second = categories.Add("Second")!.Id;
        var third = categories.Add("Third")!.Id;
        quote.SetAllocated(product, first, true);
        quote.SetAllocated(product, second, true);
        quote.SetAllocated("FC", second, true);
        var otherProduct = quote.Benefit("FC", second);
        var otherQuote = new Quote("Other", products: provider.GetRequiredService<ProductRegistry>());
        otherQuote.SetAllocated(product, second, true);
        var otherQuoteBenefit = otherQuote.Benefit(product, second);
        var members = quote.Members;
        var detail = NewDetail(product);
        quote.Benefits.SetBenefitDetail(product, first, detail);
        var cell = new MutableCell { Values = [5] };
        quote.Benefits.SetBenefitCell(product, first, cell);
        quote.CopyBenefitCategory(product, first, second, categories);
        var copy = quote.Benefits.GetBenefitDetail(product, second)!;
        Assert.NotSame(detail, copy);
        MutateDetail(copy);
        AssertDetailUnchanged(detail);
        var copiedCell = Assert.IsType<MutableCell>(quote.Benefits.GetBenefitCell(product, second));
        copiedCell.Values[0] = 9;
        Assert.Equal(5, cell.Values[0]);
        Assert.Same(otherProduct, quote.Benefit("FC", second));
        Assert.Same(otherQuoteBenefit, otherQuote.Benefit(product, second));
        Assert.Same(members, quote.Members);
        Assert.Null(otherQuote.Benefits.GetBenefitDetail(product, second));
        Assert.Null(quote.Benefits.GetBenefitDetail(product, third));
        Assert.False(quote.IsAllocated(product, third));
    }

    [Fact]
    public async Task CopyWithoutSourceDetailOrCellClearsOnlyDestinationValues()
    {
        using var provider = await CreateProviderAsync();
        var quote = new Quote("Synthetic", products: provider.GetRequiredService<ProductRegistry>());
        var categories = new CategorySet();
        var first = categories.Add("First")!.Id;
        var second = categories.Add("Second")!.Id;
        quote.SetAllocated("GLA", first, true);
        quote.SetAllocated("GLA", second, true);
        quote.Benefits.SetBenefitDetail("GLA", second, new OrbProductDetail());
        quote.Benefits.SetBenefitCell("GLA", second, new MutableCell());
        quote.Benefits.SetBenefitDetail("FC", second, new ExtFcBenefit());
        quote.CopyBenefitCategory("GLA", first, second, categories);
        Assert.Null(quote.Benefits.GetBenefitDetail("GLA", second));
        Assert.Null(quote.Benefits.GetBenefitCell("GLA", second));
        Assert.NotNull(quote.Benefits.GetBenefitDetail("FC", second));
    }

    private static IBenefitValue NewDetail(string product) => product switch
    {
        "GIP" => new GipTipBenefit(),
        "Extended Family Cover" => new ExtFcBenefit(),
        _ => new OrbProductDetail { AgeBands = [new OrbAgeBand { StartAge = 30 }] }
    };

    private static void MutateDetail(IBenefitValue detail)
    {
        switch (detail)
        {
            case GipTipBenefit gip: gip.Initial.Layers[0].Pct = 0.1m; break;
            case ExtFcBenefit family: family.ParentBands[0].StartAge = 10; break;
            case OrbProductDetail orb: orb.AgeBands[0].StartAge = 10; break;
        }
    }

    private static void AssertDetailUnchanged(IBenefitValue detail)
    {
        switch (detail)
        {
            case GipTipBenefit gip: Assert.Equal(0.75m, gip.Initial.Layers[0].Pct); break;
            case ExtFcBenefit family: Assert.Equal(30, family.ParentBands[0].StartAge); break;
            case OrbProductDetail orb: Assert.Equal(30m, orb.AgeBands[0].StartAge); break;
        }
    }

    private static async Task<ServiceProvider> CreateProviderAsync()
    {
        var services = new ServiceCollection().AddTenderToolApplication();
        services.AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync());
        return services.BuildServiceProvider(validateScopes: true);
    }

    private sealed class MutableCell : IBenefitValue
    {
        public List<int> Values { get; set; } = [];
        public IBenefitValue Copy() => new MutableCell { Values = [.. Values] };
    }

    private sealed class FailingCopy : IBenefitValue
    {
        public IBenefitValue Copy() => throw new InvalidOperationException("Synthetic copy failure");
    }
}
