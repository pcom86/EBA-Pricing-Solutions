#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using TenderTool.Domain.Quotes;

namespace TenderTool.Web.Components.Quotes;

public partial class QuotePortDialog
{
    [Parameter, EditorRequired]
    public IReadOnlyList<Quote> Quotes { get; set; } = [];

    [Parameter]
    public bool Busy { get; set; }

    [Parameter]
    public string? Error { get; set; }

    [Parameter]
    public EventCallback<(int? BenefitsFromIndex, int? MembersFromIndex)> OnCreate { get; set; }

    [Parameter]
    public EventCallback OnCancel { get; set; }

    private int? _benefitsFromIndex;
    private int? _membersFromIndex;
    private bool _initialized;

    protected override void OnParametersSet()
    {
        if (_initialized)
        {
            return;
        }

        _benefitsFromIndex = Quotes.Count - 1;
        _membersFromIndex = Quotes.Count - 1;
        _initialized = true;
    }

    private Task CreateAsync() =>
        OnCreate.InvokeAsync((_benefitsFromIndex, _membersFromIndex));

    private Task CancelAsync() => OnCancel.InvokeAsync();

    private Task HandleKeyDown(KeyboardEventArgs args) =>
        args.Key == "Escape" ? CancelAsync() : Task.CompletedTask;
}
