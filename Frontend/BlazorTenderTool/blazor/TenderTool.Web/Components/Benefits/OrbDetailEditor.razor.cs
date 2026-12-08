#nullable enable

using System.Data.Common;
using System.Globalization;
using Microsoft.AspNetCore.Components;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;
using TenderTool.Web.Validation;
using DetailEditor = TenderTool.Application.Benefits.OrbDetailEditor;

namespace TenderTool.Web.Components.Benefits;

public partial class OrbDetailEditor
{
    [Inject] private DetailEditor Editor { get; set; } = default!;
    [Inject] private ILogger<OrbDetailEditor> Logger { get; set; } = default!;
    [Parameter, EditorRequired] public string ProductCode { get; set; } = "";
    [Parameter, EditorRequired] public CategoryId CategoryId { get; set; }
    [Parameter] public string? IncludeOrb { get; set; }

    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly List<string> _ageInputs = [];
    private readonly List<decimal?> _ageValues = [];
    private readonly Dictionary<string, string> _numericInputs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _invalidNumbers = new(StringComparer.Ordinal);
    private (bool IsAge, int Row)? _pendingTableInput;
    private CancellationTokenSource? _debounce;
    private Task? _scheduledSave;
    private OrbProductDetail? _draft;
    private Quote? _quote;
    private string? _loadedProduct;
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
            && ProductCode == _loadedProduct && CategoryId == _loadedCategory)
        {
            if (!_dirty) _issues = VisibleIssues(Editor.Validate(ProductCode, CategoryId, _quote, _draft));
            return;
        }
        if (_dirty)
        {
            _error = "Save the current ORB details before changing category or product.";
            return;
        }

        (_quote, _draft) = Editor.Load(ProductCode, CategoryId);
        _loadedProduct = ProductCode;
        _loadedCategory = CategoryId;
        _ageInputs.Clear();
        _ageValues.Clear();
        _ageValues.AddRange(_draft.AgeBands.Select(band => band.StartAge));
        _ageInputs.AddRange(_draft.AgeBands.Select(band =>
            band.StartAge?.ToString(CultureInfo.InvariantCulture) ?? ""));
        while (_ageInputs.Count < 5)
        {
            _ageInputs.Add("");
            _ageValues.Add(null);
        }
        _numericInputs.Clear();
        _invalidNumbers.Clear();
        _pendingTableInput = null;
        _issues = VisibleIssues(Editor.Validate(ProductCode, CategoryId, _quote, _draft));
        _error = null;
        _status = "Details have not been saved from this editor yet.";
    }

    private bool ShowSection(string? section) => DetailEditor.ShowSection(section, _draft!);

    private bool ShowField(string key) => DetailEditor.ShowField(key, _draft!);

    private async Task SetFieldAsync(OrbFieldInfo field, ChangeEventArgs args)
    {
        if (_draft is null) throw new InvalidOperationException("No ORB detail is loaded.");
        var text = args.Value?.ToString() ?? "";
        if (field.FieldKind != OrbFieldKind.NumericFree && text.Length != 0
            && !Editor.Choices(field, _draft).Contains(text, StringComparer.Ordinal))
        {
            _error = "The selected ORB value is not available.";
            return;
        }
        if (field.FieldKind == OrbFieldKind.NumericFree) TrackNumber(field.Key, text);
        DetailEditor.SetFieldValue(_draft, field.Key, text);
        if (field.Key == "rand_or_multiple") Editor.RefreshConditionalValues(_draft);
        await MarkDirtyAsync();
    }

    private void SetAgeInput(int row, ChangeEventArgs args)
    {
        _ageInputs[row] = args.Value?.ToString() ?? "";
        _pendingTableInput = (true, row);
    }

    private async Task SetAgeAsync(int row, ChangeEventArgs args)
    {
        if (_draft is null) throw new InvalidOperationException("No ORB detail is loaded.");
        if (_pendingTableInput == (true, row)) _pendingTableInput = null;
        _ageInputs[row] = args.Value?.ToString() ?? "";
        var key = $"age-{row}";
        if (DetailEditor.TrySetAgeBand(_ageValues, row, _ageInputs[row])) _invalidNumbers.Remove(key);
        else
        {
            _invalidNumbers.Add(key);
            _ageInputs[row] = _ageValues[row]?.ToString(CultureInfo.InvariantCulture) ?? "";
        }
        _draft.AgeBands = _ageValues.Where(value => value is not null)
            .Select(value => new OrbAgeBand { StartAge = value }).ToList();
        await MarkDirtyAsync();
    }

    private void SetFlexInput(int row, ChangeEventArgs args)
    {
        _numericInputs[$"flex-{row}"] = args.Value?.ToString() ?? "";
        _pendingTableInput = (false, row);
    }

    private async Task SetFlexMultipleAsync(int row, ChangeEventArgs args)
    {
        if (_draft is null) throw new InvalidOperationException("No ORB detail is loaded.");
        if (_pendingTableInput == (false, row)) _pendingTableInput = null;
        var text = args.Value?.ToString() ?? "";
        var key = $"flex-{row}";
        _numericInputs[key] = text;
        if (DetailEditor.TrySetFlexMultiple(_draft, row, text)) _invalidNumbers.Remove(key);
        else
        {
            _invalidNumbers.Add(key);
            _numericInputs[key] = _draft.FlexCategories[row].Multiple?.ToString(CultureInfo.InvariantCulture) ?? "";
        }
        await MarkDirtyAsync();
    }

    private void TrackNumber(string key, string text)
    {
        _numericInputs[key] = text;
        if (!string.IsNullOrWhiteSpace(text) && DetailEditor.ParseNumber(text) is null)
            _invalidNumbers.Add(key);
        else _invalidNumbers.Remove(key);
    }

    private string NumberText(string key, decimal? value) =>
        _numericInputs.TryGetValue(key, out var text) ? text : value?.ToString(CultureInfo.InvariantCulture) ?? "";

    private string AgePreview(int row)
    {
        var value = DetailEditor.ParseNumber(_ageInputs[row]);
        if (value is null) return "";
        var previous = _ageInputs.Take(row).Select(DetailEditor.ParseNumber).LastOrDefault(number => number is not null);
        return previous is null ? $"Up to age {value}" : $"Over {previous} up to {value}";
    }

    private ValidationTarget Target(string path) => new(ProductCode, path,
        _loadedCategory.Value.ToString(CultureInfo.InvariantCulture));

    private ValidationIssue PresentIssue(Issue issue)
    {
        var presented = LegacyValidationAdapter.FromIssue(issue);
        return issue.Field is not ("age_band_start_age" or "flex_category_multiple")
            && Editor.MasterData.Fields.Any(field => field.Key == issue.Field)
            ? LegacyValidationAdapter.Field(presented, Target(issue.Field)) : presented;
    }

    private IReadOnlyList<ValidationIssue> TargetIssues(ValidationTarget target, string inputKey)
    {
        var issues = LegacyValidationAdapter.ForTarget(_issues, target).ToList();
        if (_invalidNumbers.Contains(inputKey))
        {
            var message = inputKey.StartsWith("age-", StringComparison.Ordinal)
                || inputKey.StartsWith("flex-", StringComparison.Ordinal)
                ? "Invalid table values retain their previous values."
                : "Unparseable numbers are saved as blank.";
            issues.Add(new ValidationIssue(target.Form, target.Path, _loadedCategory.Value, message));
        }
        return issues;
    }

    private Task AddAgeBandAsync()
    {
        if (_ageInputs.Count >= OrbDetails.MaxAgeBands) return Task.CompletedTask;
        _ageInputs.Add("");
        _ageValues.Add(null);
        return MarkDirtyAsync();
    }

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
            await InvokeAsync(async () => { await FlushSavedAsync(); StateHasChanged(); });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Logger.LogDebug("ORB detail debounce was cancelled.");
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
        if (_pendingTableInput is { } pending)
        {
            var value = pending.IsAge ? _ageInputs[pending.Row] : _numericInputs[$"flex-{pending.Row}"];
            var args = new ChangeEventArgs { Value = value };
            if (pending.IsAge) await SetAgeAsync(pending.Row, args);
            else await SetFlexMultipleAsync(pending.Row, args);
        }
        return await FlushSavedAsync();
    }

    private async Task<bool> FlushSavedAsync()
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
        if (_draft is null || _quote is null || _loadedProduct is null)
            throw new InvalidOperationException("No ORB detail is loaded.");
        var revision = _revision;
        _busy = true;
        var invalidTable = _invalidNumbers.Any(key => key.StartsWith("flex-", StringComparison.Ordinal)
            || key.StartsWith("age-", StringComparison.Ordinal));
        var invalidOther = _invalidNumbers.Any(key => !key.StartsWith("flex-", StringComparison.Ordinal)
            && !key.StartsWith("age-", StringComparison.Ordinal));
        _error = (invalidTable, invalidOther) switch
        {
            (true, true) => "Invalid table values retain their previous values; other unparseable numbers are saved as blank.",
            (true, false) => "Invalid table values retain their previous values.",
            (false, true) => "Unparseable numbers are saved as blank.",
            _ => null
        };
        try
        {
            _issues = VisibleIssues(await Editor.SaveAsync(_loadedProduct, _loadedCategory, _quote, _draft));
            _dirty = revision != _revision;
            _status = "Details saved locally.";
            return true;
        }
        catch (Exception exception) when (exception is AutosaveException or IOException or DbException or InvalidOperationException)
        {
            Logger.LogError(exception, "ORB detail save failed.");
            _error = $"Details were not saved: {exception.Message}";
            _status = "Correct the problem and retry saving.";
            return false;
        }
        finally { _busy = false; }
    }

    private IReadOnlyList<Issue> VisibleIssues(IReadOnlyList<Issue> savedIssues)
    {
        if (!DetailEditor.IsVisible(IncludeOrb)) return savedIssues;
        var issues = savedIssues.ToList();
        issues.RemoveAll(issue => issue.Field.StartsWith("age_bands.", StringComparison.Ordinal));
        issues.AddRange(AgeBandValidation.ValidateIncreasingThresholds(_ageInputs.Cast<object?>())
            .Select(issue => new Issue(_loadedProduct!, $"age_bands.{issue.Row}", _loadedCategory.Value, issue.Message)
            {
                Targets = issue.Row < 0 ? [] : issue.Fields.Select(field =>
                    Target($"age_bands.{issue.Row}.{field}")).ToArray(),
                RelatedRow = issue.OtherRow
            }));
        return issues;
    }

    public async ValueTask DisposeAsync()
    {
        CancelScheduledSave();
        if (_scheduledSave is not null) await _scheduledSave;
        if (!await FlushAsync()) Logger.LogWarning("ORB details could not be saved during disposal.");
        _saveGate.Dispose();
    }
}
