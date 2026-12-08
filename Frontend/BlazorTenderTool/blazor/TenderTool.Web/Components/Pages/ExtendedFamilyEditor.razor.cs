#nullable enable

using System.Data.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;
using TenderTool.Application.Benefits;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Categories;
using DetailComponent = TenderTool.Web.Components.Benefits.ExtendedFamilyDetailEditor;

namespace TenderTool.Web.Components.Pages;

public partial class ExtendedFamilyEditor : IAsyncDisposable
{
    [Inject] private ExtendedFamilyDetailEditor Editor { get; set; } = default!;
    private const string CopyProductCode = "Extended Family Cover";
    [Inject] private QuoteService Quotes { get; set; } = default!;
    [Inject] private LocalAutosaveSession Autosave { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime JavaScript { get; set; } = default!;
    [Inject] private ILogger<ExtendedFamilyEditor> Logger { get; set; } = default!;

    private readonly CancellationTokenSource _stop = new();
    private DetailComponent? _detail;
    private IReadOnlyList<Category> _categories = [];
    private int? _selectedCategoryCode;
    private bool _busy;
    private bool _saveFailed;
    private string? _error;
    private string _status = "Benefit changes have not been saved from this page yet.";
    private Task? _activeOperation;
    private IJSObjectReference? _navigationModule;
    private DotNetObjectReference<ExtendedFamilyEditor>? _navigationReference;

    protected override void OnInitialized() => RefreshCategories();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        _navigationModule = await JavaScript.InvokeAsync<IJSObjectReference>(
            "import", _stop.Token, "./js/accidentalDeathNavigation.js");
        _navigationReference = DotNetObjectReference.Create(this);
        await _navigationModule.InvokeVoidAsync("attach", _stop.Token, _navigationReference);
    }

    private async Task SelectCategoryAsync(ChangeEventArgs args)
    {
        if (!await WaitForSaveAsync()) return;
        if (int.TryParse(args.Value?.ToString(), out var code)
            && _categories.Any(category => category.Id.Value == code)) _selectedCategoryCode = code;
    }

    private async Task SwitchQuoteAsync(int index)
    {
        if (!await WaitForSaveAsync()) return;
        await RunAsync(async () =>
        {
            var result = Quotes.TrySwitchQuote(index);
            if (!result.Succeeded) throw new InvalidOperationException(result.Error);
            RefreshCategories();
            await SaveAsync();
        });
    }

    private async Task CopyCompletedAsync(int destination)
    {
        _selectedCategoryCode = destination;
        await SaveAsync();
    }

    private Task RetrySaveAsync() => RunAsync(async () =>
    {
        if (_detail is not null && !await _detail.FlushAsync()) return;
        await SaveAsync();
    });

    private async Task SaveAsync()
    {
        await Autosave.SaveAsync(_stop.Token);
        _saveFailed = false;
        _status = "Saved locally.";
    }

    private Task RunAsync(Func<Task> action)
    {
        if (_busy || _stop.IsCancellationRequested) return Task.CompletedTask;
        _busy = true;
        _error = null;
        _activeOperation = RunOperationAsync(action);
        return _activeOperation;
    }

    private async Task RunOperationAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception exception) when (exception is AutosaveException or DbException or IOException or InvalidOperationException)
        {
            Logger.LogError(exception, "Extended Family local save failed.");
            _saveFailed = true;
            _error = "Local save failed. Retry local save before closing.";
            _status = "Local save FAILED.";
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Extended Family editor operation cancelled.");
        }
        finally { _busy = false; }
    }

    private async Task<bool> WaitForSaveAsync()
    {
        if (_activeOperation is { } active) await active;
        if (_saveFailed) return false;
        return _detail is null || await _detail.FlushAsync();
    }

    private async Task BeforeNavigationAsync(LocationChangingContext context)
    {
        if (!await WaitForSaveAsync())
        {
            context.PreventNavigation();
            await InvokeAsync(StateHasChanged);
        }
    }

    [JSInvokable]
    public async Task NavigateWithinEditorAsync(string targetLocation)
    {
        if (await WaitForSaveAsync()) Navigation.NavigateTo(Navigation.ToBaseRelativePath(targetLocation));
        else await InvokeAsync(StateHasChanged);
    }

    private void RefreshCategories()
    {
        _categories = Editor.AllocatedCategories();
        if (!_categories.Any(category => category.Id.Value == _selectedCategoryCode))
            _selectedCategoryCode = _categories.FirstOrDefault()?.Id.Value;
        if (_selectedCategoryCode is null) _detail = null;
    }

    private static string CategoryLabel(Category category) =>
        string.IsNullOrEmpty(category.Name) ? $"Category {category.Id.Value}" : category.Name;

    public async ValueTask DisposeAsync()
    {
        if (!await WaitForSaveAsync()) Logger.LogWarning("Extended Family changes could not be saved before disposal.");
        await _stop.CancelAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Autosave.ReleaseAsync(timeout.Token);
        }
        catch (Exception exception) when (exception is AutosaveException or OperationCanceledException)
        {
            Logger.LogWarning(exception, "Extended Family autosave lease release failed.");
        }
        finally
        {
            try { await DisposeNavigationModuleAsync(); }
            finally { _stop.Dispose(); }
        }
    }

    private async ValueTask DisposeNavigationModuleAsync()
    {
        try
        {
            if (_navigationModule is null) return;
            await _navigationModule.InvokeVoidAsync("detach");
            await _navigationModule.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            Logger.LogDebug("Extended Family navigation module was unavailable during disposal.");
        }
        finally { _navigationReference?.Dispose(); }
    }
}
