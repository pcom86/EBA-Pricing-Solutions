#nullable enable

using TenderTool.Domain.Categories;

namespace TenderTool.Domain.Core;

public static class Categories
{
    public static CategorySet Of(params string?[]? names)
    {
        var categories = new CategorySet();
        if (names is null)
        {
            categories.Add();
            return categories;
        }

        foreach (var name in names)
        {
            categories.Add(name);
        }

        return categories;
    }
}
