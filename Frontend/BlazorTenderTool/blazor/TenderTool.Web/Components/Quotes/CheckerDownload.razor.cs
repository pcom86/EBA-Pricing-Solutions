#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using TenderTool.Application.Import;
using TenderTool.Domain.Core;

namespace TenderTool.Web.Components.Quotes;

public partial class CheckerDownload : IAsyncDisposable
{
    [Inject] private AppState State { get; set; } = default!;
    [Inject] private CheckerPackageBuilder Builder { get; set; } = default!;
    [Inject] private IJSRuntime JavaScript { get; set; } = default!;
    [Inject] private ILogger<CheckerDownload> Logger { get; set; } = default!;

    private readonly CancellationTokenSource _stop = new();
    private IJSObjectReference? _module;
    private Task? _operation;
    private bool _busy;
    private string? _status;
    private string? _error;

    private Task DownloadAsync()
    {
        if (_busy || _stop.IsCancellationRequested) return Task.CompletedTask;
        _busy = true;
        _error = null;
        _status = "Preparing checker package...";
        return _operation = ExecuteAsync();
    }

    private async Task ExecuteAsync()
    {
        try
        {
            var file = Builder.Current(State);
            _module ??= await JavaScript.InvokeAsync<IJSObjectReference>(
                "import", _stop.Token, "./js/progressFiles.js");
            using var stream = new MemoryStream(file.Content, writable: false);
            using var reference = new DotNetStreamReference(stream, leaveOpen: true);
            await _module.InvokeVoidAsync("download", _stop.Token, file.FileName, reference);
            _status = "Download handed to your browser. Check your downloads.";
        }
        catch (CtrExportBlockedException exception)
        {
            _error = exception.Message;
            _status = "Checker package blocked.";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or ArgumentException or JSException or System.Xml.XmlException)
        {
            Logger.LogWarning("Checker package failed ({FailureType}).", exception.GetType().Name);
            _error = "Checker package could not be generated or downloaded.";
            _status = null;
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch (OperationCanceledException)
        {
            _error = "Checker package download timed out.";
            _status = null;
        }
        finally { _busy = false; }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        if (_operation is not null) await _operation;
        if (_module is not null)
        {
            try { await _module.DisposeAsync(); }
            catch (JSException) { Logger.LogDebug("Checker download browser module was unavailable."); }
        }
        _stop.Dispose();
    }
}
