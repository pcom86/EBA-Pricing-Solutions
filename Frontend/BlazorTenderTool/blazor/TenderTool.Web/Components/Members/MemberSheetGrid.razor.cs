#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using TenderTool.Application.Members;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;
using TenderTool.Web.Validation;

namespace TenderTool.Web.Components.Members;

public partial class MemberSheetGrid : IAsyncDisposable
{
    [Inject] private MemberSheetEditor Editor { get; set; } = default!;
    [Inject] private CategoryMasterData MasterData { get; set; } = default!;
    [Inject] private IJSRuntime JavaScript { get; set; } = default!;
    [Inject] private ILogger<MemberSheetGrid> Logger { get; set; } = default!;
    [Inject] private ValidationState Validation { get; set; } = default!;

    [Parameter, EditorRequired] public string Sheet { get; set; } = string.Empty;
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public EventCallback<Action> OnMutation { get; set; }
    [Parameter] public bool OnlyAttention { get; set; }
    [Parameter] public IReadOnlyList<ValidationIssue> Issues { get; set; } = [];
    [Parameter] public bool Validated { get; set; }
    [Parameter] public EventCallback<string> OnNavigation { get; set; }

    private ElementReference _grid;
    private IJSObjectReference? _module;
    private DotNetObjectReference<MemberSheetGrid>? _reference;
    private MemberChoiceOptions _choices = default!;
    private int? _pendingRemoval;
    private readonly MemberInputEvents _inputEvents = new();
    private readonly Dictionary<(MemberRow Row, int Column), string> _pendingInputs = [];
    private readonly MemberValidationProjection _validationProjection = new();
    private readonly string _validationScope = Guid.NewGuid().ToString("N");
    private IReadOnlyList<MemberRow>? _validatedRows;
    private IReadOnlyList<ValidationIssue>? _projectedIssues;
    private IReadOnlyList<ValidationIssue> _projection = [];
    private IReadOnlyList<MemberRow> Rows => Editor.Rows(Sheet);
    private IReadOnlyList<MemberSheetColumn> Columns => Editor.Columns(Sheet);
    private ICollection<(MemberRow Row, int Index, int Position)> IndexedRows =>
        MemberCensusValidation.VisibleRows(Rows, OnlyAttention)
            .Select((item, position) => (item.Row, item.Index, position)).ToArray();

    protected override void OnInitialized() => _choices = new MemberChoiceOptions(MasterData);

    protected override void OnParametersSet()
    {
        var rows = Rows;
        if (ReferenceEquals(rows, _validatedRows) && ReferenceEquals(Issues, _projectedIssues)) return;
        var currentRows = rows.ToHashSet();
        foreach (var key in _pendingInputs.Keys.Where(key => !currentRows.Contains(key.Row)).ToArray())
            _pendingInputs.Remove(key);
        _projection = ReferenceEquals(Issues, _projectedIssues)
            ? _validationProjection.RetainCurrentRows(rows, _projection)
            : _validationProjection.Project(Sheet, rows, Columns, Issues);
        Validation.Replace(_validationScope, _projection);
        _validatedRows = rows;
        _projectedIssues = Issues;
    }

    private ValidationFieldContext ValidationFor(MemberRow row, MemberSheetColumn column, int index, int columnIndex)
    {
        var target = _validationProjection.Target(Sheet, row, column.Field ?? string.Empty);
        var issues = column.Field is null ? [] : Validation.For(_validationScope, target);
        return new ValidationFieldContext($"member-validation-{index}-{columnIndex}", target, issues);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        _module = await JavaScript.InvokeAsync<IJSObjectReference>("import", "./js/memberSheetPaste.js");
        _reference = DotNetObjectReference.Create(this);
        await _module.InvokeVoidAsync("attach", _grid, _reference);
    }

    private IReadOnlyList<string>? Choices(MemberSheetColumn column) => column.Field switch
    {
        "gender" => _choices.Genders,
        "status" => _choices.Statuses,
        _ when column.Kind == MemberSheetColumnKind.Flag => _choices.Judgements,
        _ => null
    };

    private static bool Editable(MemberSheetColumn column) =>
        column.Field is not null
        && column.Kind is not (MemberSheetColumnKind.ReadOnly or MemberSheetColumnKind.Calculated);

    private ValidationIssue? IssueFor(int row, MemberSheetColumn column) =>
        MemberCensusValidation.FindIssue(Issues, row, column.Field);

    private string InputValue(MemberRow row, int column, string current) =>
        _pendingInputs.TryGetValue((row, column), out var pending) ? pending : current;

    private Task StageInputAsync(MemberRow row, int column, ChangeEventArgs args)
    {
        _pendingInputs[(row, column)] = args.Value?.ToString() ?? string.Empty;
        return Task.CompletedTask;
    }

    public async Task CommitPendingAsync()
    {
        if (_pendingInputs.Count == 0) return;
        var indices = Rows.Select((row, index) => (row, index))
            .ToDictionary(item => item.row, item => item.index);
        var pending = _pendingInputs
            .Where(item => indices.ContainsKey(item.Key.Row)
                && item.Key.Column < Columns.Count
                && Editor.Display(item.Key.Row, Columns[item.Key.Column]) != item.Value)
            .ToArray();
        if (pending.Length == 0)
        {
            _pendingInputs.Clear();
            return;
        }

        await OnMutation.InvokeAsync(() =>
        {
            foreach (var item in pending)
            {
                Editor.Edit(Sheet, indices[item.Key.Row], item.Key.Column, item.Value);
            }
        });

        foreach (var item in pending)
        {
            if (item.Key.Column < Columns.Count
                && Editor.Display(item.Key.Row, Columns[item.Key.Column]) == item.Value)
            {
                _pendingInputs.Remove(item.Key);
            }
        }
    }

    [JSInvokable]
    public Task NavigateShortcutAsync(bool previous) => NavigateAsync(previous ? -1 : 1, false);

    public async Task NavigateAsync(int direction, bool includeWarnings)
    {
        if (_module is null || Disabled) return;
        var cells = MemberIssueNavigation.Cells(Rows, Columns, Issues, OnlyAttention, includeWarnings);
        var selected = await _module.InvokeAsync<int[]>("selection", _grid);
        (int Row, int Column)? current = selected.Length == 2 ? (selected[0], selected[1]) : null;
        var next = MemberIssueNavigation.Next(cells, current, direction);
        if (next is null)
        {
            await OnNavigation.InvokeAsync(!Validated ? "Run Check data first" :
                includeWarnings ? "No issues to jump to" : "No errors to jump to");
            return;
        }
        var target = cells[next.Value.Index];
        var position = IndexedRows.Single(item => item.Index == target.Row).Position;
        var focused = await _module.InvokeAsync<bool>("focusCell", _grid, target.Row, target.Column, position);
        var issue = IssueFor(target.Row, Columns[target.Column])!;
        await OnNavigation.InvokeAsync(focused
            ? $"{(includeWarnings ? "Issue" : "Error")} {next.Value.Index + 1} of {cells.Count}{(next.Value.Wrapped ? " (wrapped)" : "")}: {issue.Message}"
            : "Unable to focus the selected issue. Please retry.");
    }

    private Task AddRowAsync() => OnMutation.InvokeAsync(() => Editor.AddRow(Sheet));

    private async Task EditAsync(int row, int column, ChangeEventArgs args)
    {
        var key = (Rows[row], column);
        var text = args.Value?.ToString() ?? string.Empty;
        _pendingInputs[key] = text;
        await OnMutation.InvokeAsync(() => Editor.Edit(Sheet, row, column, text));
        if (Editor.Display(Rows[row], Columns[column]) == text) _pendingInputs.Remove(key);
    }

    private Task ClearChoiceAsync(int row, int column, KeyboardEventArgs args) =>
        args.Key == "Delete"
            ? OnMutation.InvokeAsync(() => Editor.Edit(Sheet, row, column, string.Empty))
            : Task.CompletedTask;

    [JSInvokable]
    public Task PasteAsync(int row, int column, string text) =>
        OnMutation.InvokeAsync(() => Editor.Paste(Sheet, row, column, text));

    private Task RequestRemovalAsync(int index)
    {
        if (Rows[index].IsBlank())
            return OnMutation.InvokeAsync(() => Editor.RemoveRow(Sheet, index));
        _pendingRemoval = index;
        return Task.CompletedTask;
    }

    private Task ConfirmRemovalAsync()
    {
        var index = _pendingRemoval;
        _pendingRemoval = null;
        return index is null
            ? Task.CompletedTask
            : OnMutation.InvokeAsync(() => Editor.RemoveRow(Sheet, index.Value));
    }

    private void CancelRemoval() => _pendingRemoval = null;

    public async ValueTask DisposeAsync()
    {
        Validation.Clear(_validationScope);
        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("detach", _grid);
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException exception)
            {
                Logger.LogDebug(exception, "Member grid circuit disconnected during cleanup.");
            }
        }
        _reference?.Dispose();
    }
}
