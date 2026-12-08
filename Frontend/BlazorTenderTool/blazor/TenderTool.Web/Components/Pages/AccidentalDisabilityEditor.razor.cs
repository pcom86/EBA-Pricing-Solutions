#nullable enable

using System.Data.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;
using TenderTool.Application.Benefits;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Products;
using TenderTool.Domain.Validation;

namespace TenderTool.Web.Components.Pages;

public partial class AccidentalDisabilityEditor : IAsyncDisposable
{
    [Inject] private BenefitFieldEditor.AccidentalDisabilityEditor Editor { get; set; } = default!;
    private const string CopyProductCode = "Accidental Disability";
    [Inject] private QuoteService Quotes { get; set; } = default!;
    [Inject] private LocalAutosaveSession Autosave { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime JavaScript { get; set; } = default!;
    [Inject] private ILogger<AccidentalDisabilityEditor> Logger { get; set; } = default!;

    private readonly BenefitFieldEditor.BenefitSaveLifecycle _saveLifecycle = new();
    private readonly CancellationTokenSource _stop = new();
    private IReadOnlyList<Category> _categories = [];
    private IReadOnlyList<(FieldSpec Field, ProductFieldValue? Value, bool IsEnabled)> _fields = [];
    private IReadOnlyList<ValidationIssue> _issues = [];
    private int? _selectedCategoryCode;
    private bool _busy;
    private string? _error;
    private string _saveStatus = "Benefit changes have not been saved from this page yet.";
    private Task? _activeOperation;
    private Func<Task>? _pendingFieldCommit;
    private IJSObjectReference? _navigationModule;
    private DotNetObjectReference<AccidentalDisabilityEditor>? _navigationReference;

    protected override void OnInitialized() => RefreshEditor();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        _navigationModule = await JavaScript.InvokeAsync<IJSObjectReference>(
            "import", _stop.Token, "./js/accidentalDeathNavigation.js");
        _navigationReference = DotNetObjectReference.Create(this);
        await _navigationModule.InvokeVoidAsync(
            "attach", _stop.Token, _navigationReference);
    }

    private Task SelectCategoryAsync(ChangeEventArgs args) => RunAsync(() =>
    {
        if (int.TryParse(args.Value?.ToString(), out var code))
        {
            _selectedCategoryCode = code;
            RefreshFields();
        }

        return Task.CompletedTask;
    });

    private Task SwitchQuoteAsync(int index) => RunAsync(async () =>
    {
        var result = Quotes.TrySwitchQuote(index);
        if (!result.Succeeded)
        {
            _error = result.Error;
            _saveStatus = "The active quote was not changed.";
            return;
        }

        RefreshEditor();
        await SaveAsync();
    });

    private async Task ChangeFieldAsync(string fieldKey, ProductFieldValue? value)
    {
        try
        {
            await RunAsync(async () =>
            {
                if (_selectedCategoryCode is not { } code)
                {
                    return;
                }

                var result = Editor.TryEdit(new CategoryId(code), fieldKey, value);
                if (!result.Succeeded)
                {
                    _error = result.Error;
                    _saveStatus = "The benefit field was not changed.";
                    return;
                }

                _issues = result.Issues;
                RefreshFields();
                await InvokeAsync(StateHasChanged);
                await SaveAsync();
            });
        }
        finally
        {
            _pendingFieldCommit = null;
            _saveLifecycle.SetPendingFieldCommit(false);
        }
    }

    private Task SetFieldCommitPendingAsync(Func<Task>? commit)
    {
        _pendingFieldCommit = commit;
        _saveLifecycle.SetPendingFieldCommit(commit is not null);
        return Task.CompletedTask;
    }

    private async Task<bool> PrepareCopyAsync()
    {
        if (_pendingFieldCommit is { } pending)
        {
            await pending();
            if (_error is not null) return false;
        }
        return await WaitForSaveBeforeNavigationAsync();
    }

    private async Task CopyCompletedAsync(int destination)
    {
        _selectedCategoryCode = destination;
        RefreshFields();
        await SaveAsync();
    }

    private Task RetrySaveAsync() => RunAsync(SaveAsync);

    private async Task SaveAsync()
    {
        _saveStatus = "Saving Accidental Disability changes...";
        await _saveLifecycle.SaveAsync(token => Autosave.SaveAsync(token));
        if (Autosave.Current is not { } saved)
        {
            throw new InvalidOperationException("The local save did not return a saved workspace.");
        }

        _saveStatus = $"Saved locally at {saved.SavedAt.ToLocalTime():T}.";
    }

    private Task RunAsync(Func<Task> action)
    {
        if (_busy || _stop.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        _busy = true;
        _error = null;
        _activeOperation = RunOperationAsync(action);
        return _activeOperation;
    }

    private async Task RunOperationAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exception) when (
            exception is AutosaveException or DbException or IOException or InvalidOperationException)
        {
            Logger.LogError(exception, "Accidental Disability local autosave failed.");
            _error = "Local save failed. Changes may not be protected. Retry local save before closing.";
            _saveStatus = "Local save FAILED.";
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Accidental Disability editor operation cancelled with the page.");
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task BeforeInternalNavigationAsync(LocationChangingContext context)
    {
        if (_pendingFieldCommit is null
            && !_busy
            && await _saveLifecycle.WaitForNavigationAsync())
        {
            return;
        }

        var target = context.TargetLocation;
        context.PreventNavigation();
        if (await WaitForSaveBeforeNavigationAsync())
        {
            Navigation.NavigateTo(target);
            return;
        }

        await InvokeAsync(StateHasChanged);
    }

    [JSInvokable]
    public async Task NavigateWithinEditorAsync(string targetLocation)
    {
        var target = Navigation.ToBaseRelativePath(targetLocation);
        if (await WaitForSaveBeforeNavigationAsync())
        {
            Navigation.NavigateTo(target);
            return;
        }

        await InvokeAsync(StateHasChanged);
    }

    private async Task<bool> WaitForSaveBeforeNavigationAsync()
    {
        if (_pendingFieldCommit is not null)
        {
            _pendingFieldCommit = null;
            _saveLifecycle.SetPendingFieldCommit(false);
        }

        if (_activeOperation is { } activeOperation)
        {
            await activeOperation;
        }

        return await _saveLifecycle.WaitForNavigationAsync();
    }

    private void RefreshEditor()
    {
        _categories = Editor.GetAllocatedCategories();
        _selectedCategoryCode = _categories.FirstOrDefault()?.Id.Value;
        RefreshFields();
    }

    private void RefreshFields()
    {
        if (_selectedCategoryCode is not { } code
            || !_categories.Any(category => category.Id.Value == code))
        {
            _fields = [];
            _issues = [];
            return;
        }

        var categoryId = new CategoryId(code);
        _fields = Editor.GetFields(categoryId);
        _issues = Editor.GetValidationIssues(categoryId);
    }

    private IReadOnlyList<ValidationIssue> IssuesFor(string fieldKey) =>
        _issues.Where(issue => issue.Field == fieldKey).ToArray();

    private static string CategoryLabel(Category category) =>
        string.IsNullOrEmpty(category.Name)
            ? $"Category {category.Id.Value}"
            : category.Name;

    public async ValueTask DisposeAsync()
    {
        await _saveLifecycle.DisposeAsync();
        await _stop.CancelAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Autosave.ReleaseAsync(timeout.Token);
        }
        catch (AutosaveException exception)
        {
            Logger.LogWarning(exception, "Accidental Disability autosave lease will expire automatically.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogWarning("Accidental Disability autosave lease release timed out.");
        }
        finally
        {
            try
            {
                await DisposeNavigationModuleAsync();
            }
            finally
            {
                _stop.Dispose();
            }
        }
    }

    private async ValueTask DisposeNavigationModuleAsync()
    {
        try
        {
            if (_navigationModule is null)
            {
                return;
            }

            await _navigationModule.InvokeVoidAsync("detach");
            await _navigationModule.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            Logger.LogDebug("Accidental Disability navigation module was unavailable during disposal.");
        }
        finally
        {
            _navigationReference?.Dispose();
        }
    }
}
