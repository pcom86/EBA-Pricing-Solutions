#nullable enable

using System.Data.Common;
using System.Globalization;
using Microsoft.AspNetCore.Components;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Validation;
using TenderTool.Web.Validation;
using DetailEditor = TenderTool.Application.Benefits.GipTipDetailEditor;

namespace TenderTool.Web.Components.Benefits;

public partial class GipTipDetailEditor
{
    [Inject] private DetailEditor Editor { get; set; } = default!;
    [Inject] private ILogger<GipTipDetailEditor> Logger { get; set; } = default!;
    [Parameter, EditorRequired] public string ProductCode { get; set; } = "";
    [Parameter, EditorRequired] public CategoryId CategoryId { get; set; }
    [Parameter] public string? CoverType { get; set; }
    [Parameter] public EventCallback<bool> DirtyChanged { get; set; }

    private readonly Dictionary<string, string> _percentInputs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _invalidPercentages = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private CancellationTokenSource? _debounce;
    private Task? _scheduledSave;
    private GipTipBenefit? _draft;
    private Quote? _quote;
    private string? _loadedProduct;
    private CategoryId _loadedCategory;
    private IReadOnlyList<Issue> _issues = [];
    private bool _dirty;
    private bool _busy;
    private long _revision;
    private string? _error;
    private string _status = "Details have not been saved from this editor yet.";
    private bool IsFlatCover =>
        string.Equals(CoverType?.Trim(), "Flat", StringComparison.OrdinalIgnoreCase);

    private IEnumerable<(string Title, PeriodDef Period, bool Extended)> Periods
    {
        get
        {
            if (_draft is null) yield break;
            yield return ("Initial period", _draft.Initial, false);
            if (_loadedProduct == "GIP") yield return ("Extended period", _draft.Extended, true);
        }
    }

    private int VisibleLayerCount(PeriodDef period) =>
        IsFlatCover ? Math.Min(period.Layers.Count, 1) : period.Layers.Count;

    protected override void OnParametersSet()
    {
        if (_draft is not null && _quote is not null && Editor.IsActiveQuote(_quote)
            && ProductCode == _loadedProduct && CategoryId == _loadedCategory) return;
        if (_dirty)
        {
            _error = "Save or correct the current details before changing category or product.";
            return;
        }

        (_quote, _draft) = Editor.Load(ProductCode, CategoryId);
        _loadedProduct = ProductCode;
        _loadedCategory = CategoryId;
        _issues = Editor.Validate(ProductCode, CategoryId, _quote, _draft);
        _percentInputs.Clear();
        _invalidPercentages.Clear();
        _error = null;
        _status = "Details have not been saved from this editor yet.";
    }

    public async Task<bool> FlushAsync()
    {
        CancelScheduledSave();
        await _saveGate.WaitAsync();
        try
        {
            while (_dirty)
            {
                if (!await SaveOnceAsync()) return false;
            }
            return true;
        }
        finally { _saveGate.Release(); }
    }

    private async Task RetrySaveAsync() => await FlushAsync();

    private async Task<bool> SaveOnceAsync()
    {
        if (_draft is null || _quote is null || _loadedProduct is null)
            throw new InvalidOperationException("No income protection detail is loaded.");
        var revision = _revision;
        _busy = true;
        _error = _invalidPercentages.Count > 0
            ? "Unparseable percentages are saved as blank."
            : null;
        try
        {
            _issues = await Editor.SaveAsync(_loadedProduct, _loadedCategory, _quote, _draft);
            _dirty = revision != _revision;
            _status = "Details saved locally.";
            await DirtyChanged.InvokeAsync(_dirty);
            return true;
        }
        catch (Exception exception) when (exception is AutosaveException or IOException or DbException or InvalidOperationException)
        {
            Logger.LogError(exception, "Income protection detail save failed.");
            _error = $"Details were not saved: {exception.Message}";
            _status = "Correct the problem and retry saving.";
            return false;
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task MarkDirtyAsync()
    {
        _dirty = true;
        _revision++;
        _status = "Unsaved detail changes.";
        await DirtyChanged.InvokeAsync(true);
        ScheduleSave();
    }

    private void ScheduleSave()
    {
        CancelScheduledSave();
        _debounce = new CancellationTokenSource();
        _scheduledSave = SaveAfterDelayAsync(_debounce.Token);
    }

    private async Task SaveAfterDelayAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), token);
            await InvokeAsync(async () => { await FlushAsync(); StateHasChanged(); });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Logger.LogDebug("Income protection detail debounce was cancelled.");
        }
    }

    private void CancelScheduledSave()
    {
        _debounce?.Cancel();
        _debounce?.Dispose();
        _debounce = null;
    }

    private async Task SetPercentAsync(string key, ChangeEventArgs args, Action<decimal?> setValue)
    {
        var text = args.Value?.ToString()?.Trim() ?? "";
        _percentInputs[key] = text;
        var number = text.EndsWith('%') ? text[..^1].Trim() : text;
        var parsed = Coerce.AsNum(number, asInt: false);
        decimal? value = null;
        if (parsed is double parsedNumber && double.IsFinite(parsedNumber)
            && decimal.TryParse(parsedNumber.ToString("R", CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture, out var decimalNumber))
            value = decimalNumber / 100m;
        if (number.Length > 0 && value is null)
        {
            _invalidPercentages.Add(key);
            _error = "Unparseable percentages are saved as blank.";
        }
        else
        {
            _invalidPercentages.Remove(key);
            if (_invalidPercentages.Count == 0) _error = null;
        }
        setValue(value);
        await MarkDirtyAsync();
    }

    private string PercentText(string key, decimal? value) =>
        _percentInputs.TryGetValue(key, out var text)
            ? text
            : value is null ? "" : $"{(value.Value * 100m).ToString("0.####", CultureInfo.InvariantCulture)}%";

    private ValidationTarget Target(string path) =>
        new("benefit-detail", path, $"{_loadedProduct}:{_loadedCategory.Value}");

    private IReadOnlyList<ValidationIssue> IssuesFor(string path, string? percentKey = null)
    {
        var issues = LegacyValidationAdapter.ForTarget(_issues, Target(path)).ToList();
        if (percentKey is not null && _invalidPercentages.Contains(percentKey))
            issues.Add(new ValidationIssue(_loadedProduct!, path, _loadedCategory.Value,
                "Unparseable percentages are saved as blank."));
        return issues;
    }

    public async ValueTask DisposeAsync()
    {
        CancelScheduledSave();
        if (_scheduledSave is not null) await _scheduledSave;
        if (!await FlushAsync())
            Logger.LogWarning("Income protection details could not be saved during disposal.");
        _saveGate.Dispose();
    }
}
