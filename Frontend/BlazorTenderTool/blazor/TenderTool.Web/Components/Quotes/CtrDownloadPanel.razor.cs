#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using TenderTool.Application.Claims;
using TenderTool.Application.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;

namespace TenderTool.Web.Components.Quotes;

public partial class CtrDownloadPanel : IAsyncDisposable
{
    [Inject] private AppState State { get; set; } = default!;
    [Inject] private ProductRegistry Products { get; set; } = default!;
    [Inject] private ClaimsExperienceReview ClaimsReview { get; set; } = default!;
    [Inject] private IJSRuntime JavaScript { get; set; } = default!;
    [Inject] private ILogger<CtrDownloadPanel> Logger { get; set; } = default!;

    private readonly CancellationTokenSource _stop = new();
    private IJSObjectReference? _module;
    private Task? _operation;
    private bool _busy;
    private string? _error;
    private string _status = "Choose a CTR download.";
    private IReadOnlyList<string> QuotesWithClaimsErrors => State.Quotes
        .Where(quote => !ClaimsReview.Review(quote).ClaimsRequirementsMet)
        .Select(quote => quote.Name).ToArray();

    private Task DownloadCurrentAsync() => DownloadAsync(all: false);
    private Task DownloadAllAsync() => DownloadAsync(all: true);

    private Task DownloadAsync(bool all)
    {
        if (_busy || _stop.IsCancellationRequested) return Task.CompletedTask;
        _busy = true;
        _error = null;
        _status = "Preparing CTR download...";
        return _operation = ExecuteAsync(all);
    }

    private async Task ExecuteAsync(bool all)
    {
        try
        {
            var builder = new CtrDownloadBuilder(Products);
            var file = all ? builder.All(State) : builder.Current(State);
            _module ??= await JavaScript.InvokeAsync<IJSObjectReference>(
                "import", _stop.Token, "./js/progressFiles.js");
            using var stream = new MemoryStream(file.Content, writable: false);
            using var reference = new DotNetStreamReference(stream, leaveOpen: true);
            await _module.InvokeVoidAsync("download", _stop.Token, file.FileName, reference);
            _status = "Download handed to your browser. Check your downloads; disk storage cannot be confirmed here.";
        }
        catch (CtrExportBlockedException exception)
        {
            Logger.LogWarning("CTR download blocked by product dependencies.");
            _error = exception.Message;
            _status = "CTR download blocked.";
        }
        catch (Exception exception) when (
            exception is IOException or InvalidOperationException or ArgumentException or JSException
                or System.Xml.XmlException)
        {
            Logger.LogWarning("CTR download failed ({FailureType}).", exception.GetType().Name);
            _error = "CTR export or browser download failed. No successful download was confirmed.";
            _status = "CTR download failed.";
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("CTR download cancelled with the page.");
        }
        catch (OperationCanceledException)
        {
            _error = "CTR download timed out. No successful download was confirmed.";
            _status = "CTR download failed.";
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
            catch (JSException) { Logger.LogDebug("CTR download browser module was unavailable."); }
        }
        _stop.Dispose();
    }
}
