#nullable enable

using Microsoft.AspNetCore.Components;
using TenderTool.Application.Quotes;
using TenderTool.Web.Navigation;

namespace TenderTool.Web.Components.Layout;

public partial class MainLayout : IDisposable
{
    [Inject] private QuoteService Quotes { get; set; } = default!;
    [Inject] private ShellStateNotifier ShellState { get; set; } = default!;

    protected override void OnInitialized() =>
        ShellState.Changed += HandleShellStateChanged;

    private void HandleShellStateChanged(object? sender, EventArgs args) =>
        StateHasChanged();

    public void Dispose() =>
        ShellState.Changed -= HandleShellStateChanged;
}
