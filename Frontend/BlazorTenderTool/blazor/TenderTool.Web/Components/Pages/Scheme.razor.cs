#nullable enable

using System.Data.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Application.Schemes.Editing;
using TenderTool.Domain.Schemes;
using TenderTool.Domain.Validation;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.PricingApi;
using TenderTool.Web.Navigation;
using DomainScheme = TenderTool.Domain.Schemes.Scheme;

namespace TenderTool.Web.Components.Pages;

public partial class Scheme : IAsyncDisposable
{
    [Inject] private SchemeEditor Editor { get; set; } = default!;
    [Inject] private QuoteService Quotes { get; set; } = default!;
    [Inject] private LocalAutosaveSession Autosave { get; set; } = default!;
    [Inject] private AutosaveClientOptions Settings { get; set; } = default!;
    [Inject] private ILogger<Scheme> Logger { get; set; } = default!;
    [Inject] private EditorNavigationGuard NavigationGuard { get; set; } = default!;
    [Inject] private EditorInputCommitter InputCommitter { get; set; } = default!;

    private readonly CancellationTokenSource _stop = new();
    private SchemeDraft? _draft;
    private EditForm? _form;
    private IReadOnlyList<ValidationIssue> _issues = [];
    private Task? _loop;
    private Task? _operation;
    private IDisposable? _guardRegistration;
    private bool _busy;
    private bool _dirty;
    private bool _saveFailed;
    private string? _error;
    private string _saveStatus = "No Scheme changes saved in this page yet.";

    protected override void OnInitialized() =>
        _guardRegistration = NavigationGuard.Register(PrepareToLeaveAsync);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await ReloadAsync();
            _loop = RunPeriodicSavesAsync();
            StateHasChanged();
        }
    }

    private Task ReloadAsync() => RunAsync(LoadAsync);

    private async Task LoadAsync()
    {
        _draft = null;
        _form = null;
        _issues = [];
        _draft = await Editor.LoadAsync(_stop.Token);
        _issues = SchemeValidator.Validate(_draft.Value);
    }

    private async Task SwitchAsync(int index)
    {
        if (!await NavigationGuard.CanLeaveAsync())
        {
            return;
        }

        await RunAsync(async () =>
        {
            await SaveAsync();
            var result = Quotes.TrySwitchQuote(index);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(result.Error);
            }

            await LoadAsync();
        });
    }

    private Task ChangeDetailsAsync(SchemeDetails value) =>
        ChangeAsync(_draft!.Value with { Details = value });

    private Task ChangeCommissionAsync(CommissionSettings value) =>
        ChangeAsync(_draft!.Value with { Commission = value });

    private Task ChangeFeesAsync(FeeSettings value) =>
        ChangeAsync(_draft!.Value with { Fees = value });

    private Task ChangeRatingAsync(RatingSelections value) =>
        ChangeAsync(_draft!.Value with { Rating = value });

    private Task UpdateDetailsDraftAsync(SchemeDetails value) =>
        UpdateDraftAsync(_draft!.Value with { Details = value });

    private Task UpdateRatingDraftAsync(RatingSelections value) =>
        UpdateDraftAsync(_draft!.Value with { Rating = value });

    private Task UpdateDraftAsync(DomainScheme value)
    {
        if (_draft is null || _stop.IsCancellationRequested) return Task.CompletedTask;
        _draft = Editor.UpdateDraft(_draft, value);
        _issues = Editor.Commit(_draft).Issues;
        _dirty = true;
        return Task.CompletedTask;
    }

    private Task ChangeAsync(DomainScheme value) => RunAsync(async () =>
    {
        EnsureInputValid();
        _saveStatus = "Saving Scheme changes...";
        _draft = await Editor.UpdateAsync(_draft! with { Value = value }, _stop.Token);
        var result = Editor.Commit(_draft);
        _issues = result.Issues;
        _dirty = true;
        await SaveAsync();
    });

    private Task RetrySaveAsync() => RunAsync(SaveAsync);

    private async Task SaveAsync()
    {
        EnsureInputValid();
        _saveFailed = true;
        await Autosave.SaveAsync(_stop.Token);
        _saveFailed = false;
        _dirty = false;
        _saveStatus = $"Saved locally at {Autosave.Current!.SavedAt.ToLocalTime():T}.";
    }

    private void EnsureInputValid()
    {
        if (_form?.EditContext?.GetValidationMessages().Any() == true)
        {
            throw new FormatException("Correct the invalid numeric or date input before saving or switching quotes.");
        }
    }

    private Task RunAsync(Func<Task> action)
    {
        if (_busy || _stop.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        _busy = true;
        _error = null;
        return _operation = RunOperationAsync(action);
    }

    private async Task RunOperationAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (AutosaveException exception)
        {
            Logger.LogError(exception, "Scheme local autosave failed.");
            _error = "Local save failed. Changes may not be protected. Retry local save before closing.";
            _saveStatus = "Local save FAILED.";
        }
        catch (FormatException exception)
        {
            Logger.LogWarning(exception, "Invalid Scheme input prevented saving.");
            _error = exception.Message;
            _saveStatus = "Invalid input has not been saved.";
        }
        catch (Exception exception) when (
            exception is InvalidOperationException
                or DbException
                or IOException
                or HttpRequestException
                or PricingApiException)
        {
            Logger.LogError(exception, "Scheme reference loading or editing failed.");
            _error = "Scheme could not be loaded or updated. Reload and retry. If reference data is unavailable, "
                + "initialize the reference database and publish a validated snapshot with the Scheme reference importer.";
            _saveStatus = "The Scheme operation failed; no successful save is confirmed.";
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Scheme operation cancelled with the page.");
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task<bool> PrepareToLeaveAsync()
    {
        var allowed = false;
        await InvokeAsync(async () =>
        {
            if (_operation is { } pending) await pending;
            if (!CanLeave()) return;
            if (!await InputCommitter.FlushAsync()) return;
            if (_operation is { } operation) await operation;
            if (!CanLeave()) return;
            try
            {
                EnsureInputValid();
                if (_dirty) await RunAsync(SavePendingDraftAsync);
                allowed = CanLeave();
            }
            catch (FormatException exception)
            {
                Logger.LogWarning(exception, "Invalid Scheme input prevented navigation.");
                _error = exception.Message;
                _saveStatus = "Invalid input has not been saved.";
                StateHasChanged();
            }
        });
        return allowed;
    }

    private bool CanLeave() =>
        !_stop.IsCancellationRequested && _draft is not null && !_busy && !_saveFailed && _error is null;

    private async Task SavePendingDraftAsync()
    {
        _draft = await Editor.UpdateAsync(_draft!, _stop.Token);
        _issues = Editor.Commit(_draft).Issues;
        await SaveAsync();
    }

    private async Task RunPeriodicSavesAsync()
    {
        using var timer = new PeriodicTimer(Settings.SaveInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(_stop.Token))
            {
                await InvokeAsync(async () =>
                {
                    if (Autosave.IsConnected && _draft is not null && _error is null)
                    {
                        await RunAsync(SaveAsync);
                        StateHasChanged();
                    }
                });
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Periodic Scheme autosave stopped.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        _guardRegistration?.Dispose();
        await _stop.CancelAsync();
        if (_loop is not null)
        {
            await _loop;
        }

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Autosave.ReleaseAsync(timeout.Token);
        }
        catch (AutosaveException exception)
        {
            Logger.LogWarning(exception, "Scheme autosave lease will expire automatically.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogWarning("Scheme autosave lease release timed out.");
        }

        _stop.Dispose();
    }
}
