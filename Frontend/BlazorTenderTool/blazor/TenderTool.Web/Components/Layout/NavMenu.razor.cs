#nullable enable

using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Web.Navigation;

namespace TenderTool.Web.Components.Layout;

public partial class NavMenu : IDisposable
{
    [Inject] private AppState State { get; set; } = default!;
    [Inject] private ShellStateNotifier ShellState { get; set; } = default!;

    private IReadOnlyList<Product> SelectedProducts =>
        State.ActiveQuote.Selection?.Selected() ?? Array.Empty<Product>();

    protected override void OnInitialized() =>
        ShellState.Changed += HandleShellStateChanged;

    private void HandleShellStateChanged(object? sender, EventArgs args) =>
        _ = InvokeAsync(StateHasChanged);

    public void Dispose() =>
        ShellState.Changed -= HandleShellStateChanged;

    private static string ProductPath(Product product)
    {
        var slug = Regex.Replace(
            product.Code.ToLowerInvariant(),
            "[^a-z0-9]+",
            "-").Trim('-');
        return $"benefits/{slug}";
    }
}
