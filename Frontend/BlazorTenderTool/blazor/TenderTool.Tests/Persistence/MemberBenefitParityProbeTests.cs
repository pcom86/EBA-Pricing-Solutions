#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class MemberBenefitParityProbeTests
{
    [Theory]
    [InlineData("GLA", "Custom")]
    [InlineData("FC", " custom nra ")]
    [InlineData("GIP", "Custom NRA")]
    [InlineData("TIP", "Custom NRA")]
    public async Task AllocatedCustomCategoryRequiresMemberNra(string product, string nra)
    {
        using var provider = await CreateProvider();
        var state = NewState(provider);
        var category = state.AddCategory("Synthetic")!.Id;
        var quote = state.ActiveQuote;
        quote.SetAllocated(product, category, true);
        quote.Benefit(product, category)!.SetFieldValue("nra", ProductFieldValue.FromText(nra));
        quote.Members.SetSheetRows($"Member Data - {product}",
            [new MemberRow { Name = "Synthetic", CategoryFlag = category.Value }]);

        var issue = Assert.Single(MemberData.ValidateCustomNra(quote, state.Categories));
        Assert.Equal(("members", "nra", 0,
            $"{product} category {category.Value} has Custom NRA selected - this member's own NRA is required."),
            (issue.Area, issue.Field, issue.Index, issue.Message));
        var member = quote.Members.GetSheetRows($"Member Data - {product}")[0];
        member.Nra = 65;
        Assert.Empty(MemberData.ValidateCustomNra(quote, state.Categories));
        member.Nra = null;

        var copy = state.DuplicateActiveQuote();
        Assert.Single(MemberData.ValidateCustomNra(copy, state.Categories));
        var persistence = new StatePersistence(provider.GetRequiredService<ProductRegistry>());
        var reopened = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        Assert.Single(MemberData.ValidateCustomNra(reopened.Quotes[0], reopened.Categories));
        Assert.Single(MemberData.ValidateCustomNra(reopened.Quotes[1], reopened.Categories));
    }

    [Fact]
    public async Task OnlyAllocatedCustomCategoriesAndMissingMemberValuesProduceIssues()
    {
        using var provider = await CreateProvider();
        var state = NewState(provider);
        var custom = state.AddCategory("Custom")!.Id;
        var numeric = state.AddCategory("Numeric")!.Id;
        var inactive = state.AddCategory("Inactive")!.Id;
        var quote = state.ActiveQuote;
        foreach (var category in new[] { custom, numeric, inactive })
            quote.SetAllocated("GLA", category, true);
        quote.Benefit("GLA", custom)!.SetFieldValue("nra", ProductFieldValue.FromText("Custom"));
        quote.Benefit("GLA", numeric)!.SetFieldValue("nra", ProductFieldValue.FromInteger(65));
        quote.Benefit("GLA", inactive)!.SetFieldValue("nra", ProductFieldValue.FromText("Custom"));
        quote.SetAllocated("GLA", inactive, false);
        quote.Members.SetSheetRows("Member Data - GLA",
        [
            new MemberRow { Name = "Missing", CategoryFlag = custom.Value },
            new MemberRow { Name = "Provided", CategoryFlag = custom.Value, Nra = 65 },
            new MemberRow { Name = "Numeric", CategoryFlag = numeric.Value },
            new MemberRow { Name = "Inactive", CategoryFlag = inactive.Value },
            new MemberRow { Name = "Stale", CategoryFlag = 1019 }
        ]);

        var issue = Assert.Single(MemberData.ValidateCustomNra(quote, state.Categories));
        Assert.Equal(0, issue.Index);
    }

    private static async Task<ServiceProvider> CreateProvider() =>
        new ServiceCollection().AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();

    private static AppState NewState(ServiceProvider provider) =>
        new(provider.GetRequiredService<ProductRegistry>());
}
