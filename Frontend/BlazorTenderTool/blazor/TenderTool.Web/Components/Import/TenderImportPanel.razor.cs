#nullable enable

using System.Data.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using TenderTool.Application.Import;
using TenderTool.Application.Persistence;
using TenderTool.Application.Progress;
using TenderTool.Domain.Core;

namespace TenderTool.Web.Components.Import;

public partial class TenderImportPanel : IAsyncDisposable
{
    [Inject] private TenderImportWorkflow Workflow { get; set; } = default!;
    [Inject] private ProgressFileLimits Limits { get; set; } = default!;
    [Inject] private AppState State { get; set; } = default!;
    [Inject] private ILogger<TenderImportPanel> Logger { get; set; } = default!;
    [Parameter] public EventCallback<TenderImportResult> OnImported { get; set; }

    private readonly CancellationTokenSource _stop = new();
    private IBrowserFile? _selected;
    private Task? _operation;
    private int _selectionVersion;
    private bool _busy;
    private string? _error;
    private string _status = "Selecting a file does not change the current tender.";

    private void SelectFile(InputFileChangeEventArgs selection)
    {
        if (_busy) return;
        _error = null;
        _selected = selection.FileCount == 1 ? selection.File : null;
        _status = "Selecting a file does not change the current tender.";
        if (_selected is null)
            _error = "Choose exactly one tender JSON file.";
        else if (_selected.Size > Limits.MaximumUploadBytes)
        {
            _selected = null;
            _error = "The selected file exceeds the configured upload limit.";
        }
    }

    private void Cancel()
    {
        ClearSelection();
        _error = null;
        _status = "Import cancelled; the current tender was not changed.";
    }

    private void ClearSelection()
    {
        _selected = null;
        _selectionVersion++;
    }

    private Task ImportAsync()
    {
        if (_busy || _selected is null || _stop.IsCancellationRequested) return Task.CompletedTask;
        _busy = true;
        _error = null;
        _status = "Importing and saving the tender locally...";
        return _operation = ExecuteAsync(_selected);
    }

    private async Task ExecuteAsync(IBrowserFile file)
    {
        var saved = false;
        try
        {
            await using var stream = file.OpenReadStream(Limits.MaximumUploadBytes, _stop.Token);
            var result = await Workflow.ImportAsync(stream, _stop.Token);
            saved = true;
            ClearSelection();
            await OnImported.InvokeAsync(result);
            var skipped = result.Skipped.Count == 0 ? "" :
                $" {result.Skipped.Count:N0} unrecognised product tile(s) skipped: {string.Join(", ", result.Skipped)}.";
            _status = $"Imported and saved {State.Quotes.Count:N0} quote(s).{skipped}";
        }
        catch (TenderImportException exception)
        {
            Logger.LogWarning("Tender import rejected ({FailureType}).", exception.GetType().Name);
            _error = saved ? "The import was saved, but the dashboard could not refresh." : exception.Message;
            _status = saved ? "Tender saved locally." : "Import failed; the current tender was not changed.";
        }
        catch (Exception exception) when (
            exception is AutosaveException or DbException or IOException or InvalidOperationException
                or FormatException or OverflowException)
        {
            Logger.LogWarning("Tender import operation failed ({FailureType}).", exception.GetType().Name);
            _error = saved ? "The import was saved, but the dashboard could not refresh." :
                "Import or local save failed. The current tender was not replaced; retry.";
            _status = saved ? "Tender saved locally." : "Import failed; no durable replacement was confirmed.";
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Tender import cancelled with the page.");
        }
        finally { _busy = false; }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        if (_operation is not null) await _operation;
        _stop.Dispose();
    }
}
