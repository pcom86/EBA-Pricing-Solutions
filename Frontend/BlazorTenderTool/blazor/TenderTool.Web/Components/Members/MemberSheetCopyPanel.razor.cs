#nullable enable

using Microsoft.AspNetCore.Components;
using TenderTool.Domain.Rules;

namespace TenderTool.Web.Components.Members;

public partial class MemberSheetCopyPanel
{
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public EventCallback<IReadOnlyCollection<string>> OnCopy { get; set; }
    [Parameter] public EventCallback OnCancel { get; set; }
    private readonly HashSet<string> _selected = new(MemberData.FamilyCodes, StringComparer.Ordinal);

    private void SelectAll() => _selected.UnionWith(MemberData.FamilyCodes);
    private void SelectNone() => _selected.Clear();
    private void SetFamily(string family, ChangeEventArgs args)
    {
        if (args.Value is true) _selected.Add(family);
        else _selected.Remove(family);
    }

    private Task CopyAsync() => OnCopy.InvokeAsync(_selected.ToArray());
}
