#nullable enable

using System.Collections.ObjectModel;

namespace TenderTool.Domain.Categories;

public sealed class CategorySet
{
    private readonly List<Category> _items = [];
    private readonly ReadOnlyCollection<Category> _itemsView;

    public CategorySet()
    {
        _itemsView = _items.AsReadOnly();
    }

    public IReadOnlyList<Category> Items => _itemsView;

    public int Count => _items.Count;

    public IReadOnlyList<CategoryId> Codes =>
        _items.Select(category => category.Id).ToArray();

    public Category? Get(CategoryId id) =>
        _items.FirstOrDefault(category => category.Id == id);

    public string NameOf(CategoryId id) =>
        Get(id)?.Name ?? string.Empty;

    public Category? Add(string? name = null)
    {
        if (_items.Count >= CategoryId.MaximumCount)
        {
            return null;
        }

        var usedCodes = _items
            .Select(category => category.Id.Value)
            .ToHashSet();
        var value = Enumerable
            .Range(CategoryId.FirstCode, CategoryId.MaximumCount)
            .FirstOrDefault(candidate => !usedCodes.Contains(candidate), -1);

        if (value < 0)
        {
            return null;
        }

        var category = new Category(
            new CategoryId(value),
            string.IsNullOrEmpty(name)
                ? $"Category {_items.Count + 1}"
                : name);

        _items.Add(category);
        return category;
    }

    public void Restore(IEnumerable<(CategoryId Id, string Name)> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        var restored = new List<Category>();
        var ids = new HashSet<CategoryId>();
        foreach (var (id, name) in categories)
        {
            ArgumentNullException.ThrowIfNull(name);
            if (restored.Count == CategoryId.MaximumCount || !ids.Add(id))
            {
                throw new ArgumentException("Category restoration data is invalid.", nameof(categories));
            }

            restored.Add(new Category(id, name));
        }

        _items.Clear();
        _items.AddRange(restored);
    }

    public bool Rename(CategoryId id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var category = Get(id);
        if (category is null)
        {
            return false;
        }

        category.Rename(name);
        return true;
    }

    public bool Remove(CategoryId id)
    {
        var index = _items.FindIndex(category => category.Id == id);
        if (index < 0)
        {
            return false;
        }

        _items.RemoveAt(index);
        return true;
    }
}
