#nullable enable

using Microsoft.AspNetCore.Components;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Web.Navigation;

namespace TenderTool.Web.Components.Pages;

public partial class Quotes : IAsyncDisposable
{
    [Inject] private QuoteService QuoteService { get; set; } = default!;
    [Inject] private LocalAutosaveSession Autosave { get; set; } = default!;
    [Inject] private IAutosaveRepository Repository { get; set; } = default!;
    [Inject] private AutosaveDatabaseOptions Options { get; set; } = default!;
    [Inject] private ILogger<Quotes> Logger { get; set; } = default!;
    [Inject] private ShellStateNotifier ShellState { get; set; } = default!;

    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;
    private IReadOnlyList<AutosaveEntry> _recoverable = [];
    private string _autosaveStatus = "Connecting to local autosave...";
    private string? _message;
    private bool _messageIsError;
    private bool _busy = true;
    private string MessageCssClass => _messageIsError ? "alert alert-danger" : "alert alert-success";

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        _busy = false;
        await RunAsync(async () =>
        {
            await SaveAsync();
            _recoverable = await Repository.ListRecoverableAsync(_stop.Token);
        });
        _loop = RunPeriodicSavesAsync();
        StateHasChanged();
    }

    private Task RefreshRecovery() => RunAsync(async () =>
        _recoverable = await Repository.ListRecoverableAsync(_stop.Token));

    private Task Recover(AutosaveEntry entry) => RunAsync(async () =>
    {
        await Autosave.RecoverAsync(entry, _stop.Token);
        SetSavedStatus();
        _message = "Recovered a copy. The original autosave was kept.";
        _recoverable = await Repository.ListRecoverableAsync(_stop.Token);
        ShellState.NotifyChanged();
    });

    private Task Clear(AutosaveEntry entry) => RunAsync(async () =>
    {
        await Repository.ClearAsync(entry, _stop.Token);
        _recoverable = await Repository.ListRecoverableAsync(_stop.Token);
        _message = "Autosave cleared.";
    });

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy || _stop.IsCancellationRequested)
        {
            return;
        }

        _busy = true;
        _message = null;
        _messageIsError = false;
        try
        {
            await action();
        }
        catch (AutosaveException exception)
        {
            Logger.LogError(exception, "Local autosave operation failed.");
            _messageIsError = true;
            _message = exception.Message;
            _autosaveStatus = "Autosave failed. Changes may not be saved; retry before closing.";
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Local autosave stopped with the component.");
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task RunPeriodicSavesAsync()
    {
        using var timer = new PeriodicTimer(Options.SaveInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(_stop.Token))
            {
                await InvokeAsync(async () =>
                {
                    if (Autosave.IsConnected)
                    {
                        await RunAsync(SaveAsync);
                        StateHasChanged();
                    }
                });
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Periodic local autosave stopped.");
        }
    }

    private async Task SaveAsync()
    {
        await Autosave.SaveAsync(_stop.Token);
        SetSavedStatus();
    }

    private void SetSavedStatus()
    {
        if (Autosave.Current is { } entry)
        {
            _autosaveStatus = $"Saved locally at {entry.SavedAt.ToLocalTime():T}.";
        }
    }

    public async ValueTask DisposeAsync()
    {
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
            Logger.LogWarning(exception, "Autosave lease will expire automatically.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogWarning("Autosave lease release timed out; the lease will expire automatically.");
        }

        _stop.Dispose();
    }
}
