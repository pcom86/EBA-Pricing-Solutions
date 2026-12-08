#nullable enable

using Microsoft.AspNetCore.Components;
using TenderTool.Domain.Validation;
using TenderTool.Web.Validation;

namespace TenderTool.Web.Components.Validation;

public partial class ValidationField : IDisposable
{
    [Inject] private ValidationState State { get; set; } = default!;
    [Parameter, EditorRequired] public ValidationTarget Target { get; set; } = default!;
    [Parameter, EditorRequired] public RenderFragment<ValidationFieldContext> ChildContent { get; set; } = default!;
    [Parameter] public IReadOnlyList<ValidationIssue>? Issues { get; set; }
    [Parameter] public string? Scope { get; set; }

    private readonly string _scope = Guid.NewGuid().ToString("N");
    private readonly string _descriptionId = $"validation-{Guid.NewGuid():N}";
    private ValidationFieldContext _context = new(string.Empty, new ValidationTarget("", ""), []);
    private bool _updating;
    private string ActiveScope => Scope ?? _scope;

    protected override void OnInitialized() => State.Changed += OnStateChanged;

    protected override void OnParametersSet()
    {
        if (Scope is not null && Issues is not null)
            throw new InvalidOperationException("Supply either a shared scope or field issues, not both.");
        if (Issues is not null)
        {
            _updating = true;
            try { State.Replace(ActiveScope, Issues.Select(issue => LegacyValidationAdapter.Field(issue, Target))); }
            finally { _updating = false; }
        }
        Refresh();
    }

    private void OnStateChanged(string scope, ValidationTarget target)
    {
        if (_updating || scope != ActiveScope || target != Target) return;
        Refresh();
        StateHasChanged();
    }

    private void Refresh() => _context = new ValidationFieldContext(_descriptionId, Target, State.For(ActiveScope, Target));

    public void Dispose()
    {
        State.Changed -= OnStateChanged;
        if (Scope is null) State.Clear(_scope);
    }
}
