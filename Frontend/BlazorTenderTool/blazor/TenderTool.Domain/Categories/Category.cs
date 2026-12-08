#nullable enable

namespace TenderTool.Domain.Categories;

public sealed class Category
{
    internal Category(CategoryId id, string name)
    {
        Id = id;
        Name = name;
    }

    public CategoryId Id { get; }

    public string Name { get; private set; }

    internal void Rename(string name) =>
        Name = name;
}
