#nullable enable

using Microsoft.AspNetCore.Components;
using TenderTool.Application.Quotes;

namespace TenderTool.Web.Components.Members;

public partial class MemberBookCopyDialog
{
    [Inject] private QuoteService Quotes { get; set; } = default!;
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public EventCallback<int> OnConfirm { get; set; }
    [Parameter] public EventCallback OnCancel { get; set; }
    private int _sourceIndex;
    private bool _confirming;

    protected override void OnInitialized() =>
        _sourceIndex = Enumerable.Range(0, Quotes.Quotes.Count)
            .FirstOrDefault(index => index != Quotes.ActiveIndex, -1);

    private void RequestConfirmation() => _confirming = true;
    private Task ConfirmAsync() => OnConfirm.InvokeAsync(_sourceIndex);
}
