#nullable enable

using TenderTool.Domain.Products;

namespace TenderTool.Domain.Core;

public sealed class Selection
{
    public const string ON = "on";

    private readonly ProductRegistry _products;

    public Selection(
        ProductRegistry products,
        Dictionary<string, string?>? state = null)
    {
        ArgumentNullException.ThrowIfNull(products);
        _products = products;
        State = state ?? [];
    }

    public Dictionary<string, string?> State { get; }

    public static Selection AllOff(ProductRegistry products)
    {
        ArgumentNullException.ThrowIfNull(products);
        var state = products.Products.ToDictionary(
            product => product.Code,
            _ => (string?)null,
            StringComparer.Ordinal);
        return new Selection(products, state);
    }

    public bool IsOn(string code) =>
        State.TryGetValue(code, out var variant) && variant is not null;

    public string? Variant(string code) =>
        State.TryGetValue(code, out var variant) ? variant : null;

    public IReadOnlyList<Product> Selected() =>
        _products.Products.Where(product => IsOn(product.Code)).ToArray();

    public IReadOnlyList<string> SelectedCodes() =>
        Selected().Select(product => product.Code).ToArray();

    public void Set(string code, string? variantKey) =>
        State[code] = variantKey;

    public void TurnOn(string code, string? variantKey = null)
    {
        var product = _products.Get(code);
        if (product is null)
        {
            return;
        }

        State[code] = product.HasVariants()
            ? string.IsNullOrEmpty(variantKey) ? product.DefaultVariant() : variantKey
            : ON;
    }

    public void TurnOff(string code) =>
        State[code] = null;
}
