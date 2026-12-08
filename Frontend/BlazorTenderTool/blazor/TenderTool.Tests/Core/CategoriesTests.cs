#nullable enable

using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;

namespace TenderTool.Tests.Core;

public sealed class CategoriesTests
{
    [Fact]
    public void OfBuildsCategoriesInOrderAndAppliesGeneratedNames()
    {
        var categories = Categories.Of("First", null, "", "   ");

        Assert.Equal(4, categories.Count);
        Assert.Equal(
            [1000, 1001, 1002, 1003],
            categories.Codes.Select(code => code.Value));
        Assert.Equal(
            ["First", "Category 2", "Category 3", "   "],
            categories.Items.Select(category => category.Name));
    }

    [Fact]
    public void OfWithNoNamesReturnsAnEmptySetAndClampsAtMaximum()
    {
        Assert.Empty(Categories.Of().Items);

        var names = Enumerable.Range(0, CategoryId.MaximumCount + 3)
            .Select(index => $"Synthetic {index}")
            .ToArray();
        var categories = Categories.Of(names);

        Assert.Equal(CategoryId.MaximumCount, categories.Count);
        Assert.Equal(
            Enumerable.Range(
                CategoryId.FirstCode,
                CategoryId.MaximumCount),
            categories.Codes.Select(code => code.Value));
    }

    [Fact]
    public void CategorySetQueriesAndEditsPreserveOrderAndReuseFreeCodes()
    {
        var categories = Categories.Of("First", "Second", "Third");
        var secondId = categories.Items[1].Id;
        var thirdId = categories.Items[2].Id;

        Assert.Same(categories.Items[1], categories.Get(secondId));
        Assert.Equal("Third", categories.NameOf(thirdId));
        Assert.Null(categories.Get(new CategoryId(1019)));
        Assert.Equal("", categories.NameOf(new CategoryId(1019)));
        Assert.True(categories.Rename(thirdId, "Renamed"));
        Assert.False(categories.Rename(new CategoryId(1019), "Missing"));
        Assert.Equal(
            ["First", "Second", "Renamed"],
            categories.Items.Select(category => category.Name));

        Assert.True(categories.Remove(secondId));
        Assert.False(categories.Remove(new CategoryId(1019)));
        var replacement = categories.Add();

        Assert.NotNull(replacement);
        Assert.Equal(1001, replacement.Id.Value);
        Assert.Equal("Category 3", replacement.Name);
        Assert.Equal(
            ["First", "Renamed", "Category 3"],
            categories.Items.Select(category => category.Name));
    }
}
