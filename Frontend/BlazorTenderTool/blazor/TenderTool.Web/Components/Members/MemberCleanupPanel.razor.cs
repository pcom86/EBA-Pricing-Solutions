#nullable enable

using Microsoft.AspNetCore.Components;
using TenderTool.Application.Members;
using TenderTool.Domain.Rules;

namespace TenderTool.Web.Components.Members;

public partial class MemberCleanupPanel
{
    [Inject] private MemberCleanup Cleanup { get; set; } = default!;
    [Inject] private MemberSheetEditor Editor { get; set; } = default!;
    [Parameter, EditorRequired] public string Sheet { get; set; } = string.Empty;
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public EventCallback<Action> OnApply { get; set; }
    [Parameter] public EventCallback OnCancel { get; set; }

    private IReadOnlyDictionary<MemberSuggestionKey, MemberSuggestion> _suggestions =
        new Dictionary<MemberSuggestionKey, MemberSuggestion>();
    private IReadOnlyList<DuplicateGroup> _duplicates = [];
    private readonly HashSet<MemberSuggestionKey> _accepted = [];
    private readonly HashSet<int> _deleted = [];

    protected override void OnInitialized()
    {
        (_suggestions, _duplicates) = Cleanup.Preview(Sheet);
        _accepted.UnionWith(_suggestions.Keys);
    }

    private void SetSuggestion(MemberSuggestionKey key, ChangeEventArgs args)
    {
        if (args.Value is true) _accepted.Add(key);
        else _accepted.Remove(key);
    }

    private void SetDeleted(int index, ChangeEventArgs args)
    {
        if (args.Value is true) _deleted.Add(index);
        else _deleted.Remove(index);
    }

    private Task ApplyAsync() =>
        OnApply.InvokeAsync(() => Cleanup.Apply(Sheet, _suggestions, _accepted, _deleted));
}
