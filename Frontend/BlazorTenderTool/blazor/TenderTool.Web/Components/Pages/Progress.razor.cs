#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using TenderTool.Application.Persistence;
using TenderTool.Application.Progress;
using TenderTool.Application.Quotes;
using TenderTool.Web.Navigation;

namespace TenderTool.Web.Components.Pages;

public partial class Progress : IAsyncDisposable
{
    [Inject] private ProgressFileService Files { get; set; } = default!;
    [Inject] private ProgressFileLimits Limits { get; set; } = default!;
    [Inject] private QuoteService Quotes { get; set; } = default!;
    [Inject] private ShellStateNotifier ShellState { get; set; } = default!;
    [Inject] private IJSRuntime JavaScript { get; set; } = default!;
    [Inject] private ILogger<Progress> Logger { get; set; } = default!;

    private readonly CancellationTokenSource _stop = new();
    private IJSObjectReference? _module;
    private IBrowserFile? _selected;
    private Task? _operation;
    private bool _confirmed;
    private bool _busy;
    private bool _disposed;
    private int _selectionVersion;
    private string? _error;
    private string _status = "Download a copy before opening another tender.";
    private bool CanOpen => !_busy && _confirmed && _selected is not null
        && _selected.Size <= Limits.MaximumUploadBytes;

    private static string Capacity(long bytes) => $"{bytes / (1024m * 1024m):0.##} MiB ({bytes:N0} bytes)";

    private void SelectFile(InputFileChangeEventArgs selection)
    {
        if (_busy || _disposed)
        {
            return;
        }

        _selected = null;
        _confirmed = false;
        _error = null;
        _status = "File selection only. Your current tender has not changed.";
        if (selection.FileCount != 1)
        {
            Logger.LogWarning("Progress selection requires exactly one file.");
            _error = "Choose exactly one progress file.";
            return;
        }

        _selected = selection.File;
        if (_selected.Size > Limits.MaximumUploadBytes)
        {
            Logger.LogWarning("Progress selection exceeds the configured upload limit.");
            _error = "The selected file exceeds the configured upload limit. Choose a smaller progress file.";
        }
    }

    private Task DownloadAsync() => RunAsync(async () =>
    {
        var download = await Files.DownloadAsync(_stop.Token);
        _module ??= await JavaScript.InvokeAsync<IJSObjectReference>(
            "import", _stop.Token, "./js/progressFiles.js");
        using var content = new MemoryStream(download.Content, writable: false);
        using var reference = new DotNetStreamReference(content, leaveOpen: true);
        await _module.InvokeVoidAsync("download", _stop.Token, download.FileName, reference);
        _status = "Download handed to your browser. Check your downloads; disk storage cannot be confirmed here.";
    }, "Preparing a progress download...");

    private Task OpenAsync() => RunAsync(async () =>
    {
        if (!_confirmed || _selected is null || _selected.Size > Limits.MaximumUploadBytes)
        {
            throw new InvalidOperationException("A valid selection and replacement acknowledgement are required.");
        }

        await using var content = _selected.OpenReadStream(Limits.MaximumUploadBytes, _stop.Token);
        await Files.OpenAsync(content, _stop.Token);
        _selected = null;
        _confirmed = false;
        _selectionVersion++;
        _status = "Progress opened and saved locally. The current tender has been replaced.";
        ShellState.NotifyChanged();
    }, "Opening selected progress...");

    private Task RunAsync(Func<Task> action, string status)
    {
        if (_busy || _disposed)
        {
            return Task.CompletedTask;
        }

        _busy = true;
        _error = null;
        _status = status;
        return _operation = ExecuteAsync(action);
    }

    private async Task ExecuteAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (ProgressFileException exception)
        {
            ReportFailure(exception, exception.Message);
        }
        catch (AutosaveException exception)
        {
            ReportFailure(exception, "Local saving failed. Your current tender has not been replaced. "
                + "Retry before closing the application.");
        }
        catch (JSException exception)
        {
            ReportFailure(exception, "The browser could not start the download. Check the connection and retry.");
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            ReportFailure(exception, "The file transfer could not be completed. Choose the file again or retry the download.");
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Progress operation cancelled with its page.");
        }
        catch (OperationCanceledException exception)
        {
            ReportFailure(exception, "The file operation timed out. Check the browser connection and retry.");
        }
        finally
        {
            _busy = false;
        }
    }

    private void ReportFailure(Exception exception, string message)
    {
        Logger.LogWarning("Progress operation failed ({FailureType}); no successful handoff or replacement confirmed.",
            exception.GetType().Name);
        _error = message;
        _status = "The operation failed. No successful download or replacement is confirmed.";
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _stop.CancelAsync();
        if (_operation is not null)
        {
            await _operation;
        }

        try
        {
            if (_module is not null)
            {
                await _module.DisposeAsync();
            }
        }
        catch (JSException)
        {
            Logger.LogDebug("Progress browser module was unavailable during disposal.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogDebug("Progress browser module disposal was cancelled.");
        }
        finally
        {
            _stop.Dispose();
        }
    }
}
