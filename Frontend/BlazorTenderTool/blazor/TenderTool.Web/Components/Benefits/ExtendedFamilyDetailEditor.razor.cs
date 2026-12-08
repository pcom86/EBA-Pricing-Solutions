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
using DetailEditor = TenderTool.Application.Benefits.ExtendedFamilyDetailEditor;

namespace TenderTool.Web.Components.Benefits;

public partial class ExtendedFamilyDetailEditor
{
    [Inject] private DetailEditor Editor { get; set; } = default!;
    [Inject] private ILogger<ExtendedFamilyDetailEditor> Logger { get; set; } = default!;
    [Parameter, EditorRequired] public CategoryId CategoryId { get; set; }

    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly Dictionary<string, string> _inputs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _invalid = new(StringComparer.Ordinal);
    private CancellationTokenSource? _debounce;
    private Task? _scheduledSave;
    private ExtFcBenefit? _draft;
    private Quote? _quote;
    private CategoryId _loadedCategory;
    private IReadOnlyList<Issue> _issues = [];
    private bool _dirty;
    private bool _busy;
    private long _revision;
    private string? _error;
    private string _status = "Details have not been saved from this editor yet.";

    protected override void OnParametersSet()
    {
        if (_draft is not null && _quote is not null && Editor.IsActiveQuote(_quote)
            && CategoryId == _loadedCategory) return;
        if (_dirty)
        {
            _error = "Save the current details before changing category.";
            return;
        }
        (_quote, _draft) = Editor.Load(CategoryId);
        _loadedCategory = CategoryId;
        _inputs.Clear();
        _invalid.Clear();
        _issues = Editor.Validate(CategoryId, _quote, _draft);
        _error = null;
        _status = "Details have not been saved from this editor yet.";
    }

    private async Task SetChoiceAsync(bool parents, bool distribution, ChangeEventArgs args)
    {
        if (_draft is null) throw new InvalidOperationException("No Extended Family detail is loaded.");
        var value = args.Value?.ToString() ?? "";
        if (!Editor.Choices.Contains(value, StringComparer.Ordinal))
        {
            _error = "The selected value is not available.";
            return;
        }
        if (parents && distribution) _draft.ExtendedParentDistAvailable = value;
        else if (parents) _draft.ExtParentsSelected = value;
        else if (distribution) _draft.ExtendedFamilyDistAvailable = value;
        else _draft.ExtOtherFamSelected = value;
        await MarkDirtyAsync();
    }

    private async Task SetBandAsync(bool parents, int row, string field, ChangeEventArgs args)
    {
        if (_draft is null) throw new InvalidOperationException("No Extended Family detail is loaded.");
        var text = args.Value?.ToString() ?? "";
        var key = InputKey(parents, row, field);
        var band = (parents ? _draft.ParentBands : _draft.FamilyBands)[row];
        _inputs[key] = text;
        bool parsed;
        switch (field)
        {
            case "start": band.StartAge = DetailEditor.ParseAge(text); parsed = band.StartAge is not null; break;
            case "end": band.EndAge = DetailEditor.ParseAge(text); parsed = band.EndAge is not null; break;
            case "cover": band.Cover = DetailEditor.ParseCover(text); parsed = band.Cover is not null; break;
            default: throw new ArgumentException("Unknown age band field.", nameof(field));
        }
        if (!string.IsNullOrWhiteSpace(text) && !parsed) _invalid.Add(key);
        else _invalid.Remove(key);
        await MarkDirtyAsync();
    }

    private static string InputKey(bool parents, int row, string field) => $"{parents}-{row}-{field}";

    private ValidationTarget BandTarget(bool parents, int row, string field) =>
        new(DetailEditor.ProductCode, $"{(parents ? "parent_bands" : "family_bands")}.{row}.{field}",
            _loadedCategory.Value.ToString(CultureInfo.InvariantCulture));

    private IReadOnlyList<ValidationIssue> TargetIssues(ValidationTarget target, string inputKey)
    {
        var issues = LegacyValidationAdapter.ForTarget(_issues, target).ToList();
        if (_invalid.Contains(inputKey))
            issues.Add(new ValidationIssue(target.Form, target.Path, _loadedCategory.Value,
                "Unparseable numbers are saved as blank."));
        return issues;
    }

    private string BandText(bool parents, int row, string field, object? value) =>
        _inputs.TryGetValue(InputKey(parents, row, field), out var text)
            ? text : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

    private async Task MarkDirtyAsync()
    {
        _dirty = true;
        _revision++;
        _status = "Unsaved detail changes.";
        CancelScheduledSave();
        _debounce = new CancellationTokenSource();
        _scheduledSave = SaveAfterDelayAsync(_debounce.Token);
        await Task.CompletedTask;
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
            Logger.LogDebug("Extended Family detail debounce was cancelled.");
        }
    }

    private void CancelScheduledSave()
    {
        _debounce?.Cancel();
        _debounce?.Dispose();
        _debounce = null;
    }

    public async Task<bool> FlushAsync()
    {
        CancelScheduledSave();
        await _saveGate.WaitAsync();
        try
        {
            while (_dirty)
                if (!await SaveOnceAsync()) return false;
            return true;
        }
        finally { _saveGate.Release(); }
    }

    private async Task RetrySaveAsync() => await FlushAsync();

    private async Task<bool> SaveOnceAsync()
    {
        if (_draft is null || _quote is null)
            throw new InvalidOperationException("No Extended Family detail is loaded.");
        var revision = _revision;
        _busy = true;
        _error = _invalid.Count > 0 ? "Unparseable numbers are saved as blank." : null;
        try
        {
            _issues = await Editor.SaveAsync(_loadedCategory, _quote, _draft);
            _dirty = revision != _revision;
            _status = "Details saved locally.";
            return true;
        }
        catch (Exception exception) when (exception is AutosaveException or IOException or DbException or InvalidOperationException)
        {
            Logger.LogError(exception, "Extended Family detail save failed.");
            _error = $"Details were not saved: {exception.Message}";
            _status = "Correct the problem and retry saving.";
            return false;
        }
        finally { _busy = false; }
    }

    public async ValueTask DisposeAsync()
    {
        CancelScheduledSave();
        if (_scheduledSave is not null) await _scheduledSave;
        if (!await FlushAsync()) Logger.LogWarning("Extended Family details could not be saved during disposal.");
        _saveGate.Dispose();
    }
}
