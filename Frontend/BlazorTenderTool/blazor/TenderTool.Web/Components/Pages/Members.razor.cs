#nullable enable

using System.Data.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using TenderTool.Application.Import;
using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Calculators;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;
using TenderTool.Web.Components.Members;
using TenderTool.Web.Navigation;

namespace TenderTool.Web.Components.Pages;

public partial class Members : IAsyncDisposable
{
    [Inject] private MasterCensusImporter Importer { get; set; } = default!;
    [Inject] private MemberSheetEditor Editor { get; set; } = default!;
    [Inject] private MemberCensusValidation CensusValidation { get; set; } = default!;
    [Inject] private MemberCleanup Cleanup { get; set; } = default!;
    [Inject] private MemberSheetCopy SheetCopy { get; set; } = default!;
    [Inject] private MemberBookCopy BookCopy { get; set; } = default!;
    [Inject] private MemberAgeBenefit AgeBenefitCalculator { get; set; } = default!;
    [Inject] private QuoteService Quotes { get; set; } = default!;
    [Inject] private LocalAutosaveSession Autosave { get; set; } = default!;
    [Inject] private ILogger<Members> Logger { get; set; } = default!;
    [Inject] private EditorNavigationGuard NavigationGuard { get; set; } = default!;
    [Inject] private EditorInputCommitter InputCommitter { get; set; } = default!;

    private readonly CancellationTokenSource _stop = new();
    private IBrowserFile? _selected;
    private Task? _operation;
    private IDisposable? _guardRegistration;
    private bool _busy;
    private bool _saveFailed;
    private bool _confirmationRequired;
    private string? _confirmationMessage;
    private string? _error;
    private string _status = string.Empty;
    private int _selectionVersion;
    private string _sheet = MemberData.MasterSheet;
    private IReadOnlyList<ValidationIssue> _issues = [];
    private bool _validated;
    private bool _onlyAttention;
    private MemberSheetGrid? _grid;
    private string _navigationStatus = string.Empty;
    private bool _cleanupOpen;
    private bool _confirmClear;
    private bool _copyOpen;
    private bool _bookCopyOpen;
    private bool _ageBenefitOpen;

    private void SelectFile(InputFileChangeEventArgs selection)
    {
        if (_busy) return;
        _selected = selection.FileCount == 1 ? selection.File : null;
        _confirmationRequired = false;
        _error = _selected is null ? "Choose exactly one census file." : null;
        _status = "File selection only; no member data has changed.";
        if (_selected?.Size > CensusCsvReader.MaxFileBytes)
        {
            _selected = null;
            _error = "The selected census file exceeds the 250 MB limit.";
        }
    }

    private Task ImportAsync() => RunAsync(() => ImportSelectedAsync(false));
    private Task ConfirmImportAsync() => RunAsync(() => ImportSelectedAsync(true));

    private async Task ImportSelectedAsync(bool confirmed)
    {
        if (_selected is null) throw new InvalidOperationException("Choose a census file first.");
        await using var input = _selected.OpenReadStream(CensusCsvReader.MaxFileBytes, _stop.Token);
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, _stop.Token);
        var result = Importer.Import(buffer.ToArray(), _selected.Name, confirmed);
        _confirmationRequired = result.RequiresConfirmation;
        _confirmationMessage = result.RequiresConfirmation ? result.Message : null;
        _status = result.Message;
        if (!result.Imported) return;
        ClearSelection();
        RefreshValidation();
        await SaveAsync();
    }

    private void CancelImport()
    {
        ClearSelection();
        _status = "Import cancelled; member data was not changed.";
    }

    private void ClearSelection()
    {
        _selected = null;
        _confirmationRequired = false;
        _confirmationMessage = null;
        _selectionVersion++;
    }

    private async Task SwitchQuoteAsync(int index)
    {
        if (!await NavigationGuard.CanLeaveAsync())
        {
            return;
        }

        await RunAsync(async () =>
        {
            if (_saveFailed)
            {
                _error = "Retry the local save before switching quotes.";
                return;
            }
            var result = Quotes.TrySwitchQuote(index);
            if (!result.Succeeded)
            {
                _error = result.Error;
                return;
            }
            ClearSelection();
            _validated = false;
            _onlyAttention = false;
            _issues = [];
            await SaveAsync();
        });
    }

    private Task RetrySaveAsync() => RunAsync(SaveAsync);

    private Task ApplyEditAsync(Action edit) => RunAsync(async () =>
    {
        if (_cleanupOpen || _confirmClear || _copyOpen || _bookCopyOpen || _ageBenefitOpen)
            throw new InvalidOperationException("Finish or cancel the current operation before editing.");
        edit();
        RefreshValidation();
        await SaveAsync();
    });

    private void OpenCleanup()
    {
        var (suggestions, duplicates) = Cleanup.Preview(_sheet);
        if (suggestions.Count == 0 && duplicates.Count == 0)
        {
            _status = "No suggested fixes or duplicates found on this sheet.";
            return;
        }
        _cleanupOpen = true;
    }

    private void CancelCleanup() => _cleanupOpen = false;
    private void ConfirmClear() => _confirmClear = true;
    private void CancelClear() => _confirmClear = false;
    private void OpenCopy() => _copyOpen = true;
    private void CancelCopy() => _copyOpen = false;
    private void OpenBookCopy() => _bookCopyOpen = true;
    private void CancelBookCopy() => _bookCopyOpen = false;
    private void OpenAgeBenefit() => _ageBenefitOpen = true;
    private void CancelAgeBenefit() => _ageBenefitOpen = false;

    private Task CalculateAgeBenefitAsync(MemberAgeBenefitRequest request) => RunAsync(async () =>
    {
        ComputeResult result;
        try { result = AgeBenefitCalculator.Calculate(request); }
        catch (FormulaError exception)
        {
            _error = exception.Message;
            return;
        }
        catch (InvalidOperationException exception)
        {
            _error = exception.Message;
            return;
        }
        if (result.Matched.Count == 0)
        {
            _error = "No members are in that category on this sheet.";
            return;
        }
        _ageBenefitOpen = false;
        await SaveAsync();
        _status = $"{result.Calculated} value(s) written to {request.Output}; {result.Skipped} matching row(s) skipped. Calculated values are not saved for recovery.";
    });

    private Task CopyBookAsync(int sourceIndex) => RunAsync(async () =>
    {
        BookCopy.CopyFrom(sourceIndex);
        _bookCopyOpen = false;
        _validated = false;
        _onlyAttention = false;
        _issues = [];
        await SaveAsync();
    });

    private Task CopySheetsAsync(IReadOnlyCollection<string> families) => RunAsync(async () =>
    {
        var written = SheetCopy.Copy(families);
        _copyOpen = false;
        if (written.Count == 0)
        {
            _status = "No destination sheets were selected.";
            return;
        }
        RefreshValidation();
        await SaveAsync();
    });

    private Task ApplyCleanupAsync(Action cleanup) => RunAsync(async () =>
    {
        cleanup();
        _cleanupOpen = false;
        _validated = true;
        RefreshValidation();
        await SaveAsync();
    });

    private Task ClearSheetAsync() => RunAsync(async () =>
    {
        Cleanup.Clear(_sheet);
        _confirmClear = false;
        RefreshValidation();
        await SaveAsync();
    });

    private Task CheckMembersAsync() => RunAsync(async () =>
    {
        _validated = true;
        RefreshValidation();
        await SaveAsync();
    });

    private Task ChangeSheetAsync(ChangeEventArgs args) => RunAsync(async () =>
    {
        var sheet = args.Value?.ToString() ?? string.Empty;
        if (!Editor.Sheets.Contains(sheet, StringComparer.Ordinal))
            throw new InvalidOperationException("The selected member sheet is not available.");
        _sheet = sheet;
        RefreshValidation();
        if (_validated) await SaveAsync();
    });

    private Task ChangeAttentionAsync(ChangeEventArgs args) => RunAsync(async () =>
    {
        _onlyAttention = args.Value is true;
        if (!_onlyAttention) return;
        _validated = true;
        RefreshValidation();
        await SaveAsync();
    });

    private void RefreshValidation()
    {
        if (_validated) _issues = CensusValidation.Validate(_sheet);
    }

    private Task NavigateAsync(bool previous, bool includeWarnings) =>
        _grid?.NavigateAsync(previous ? -1 : 1, includeWarnings) ?? Task.CompletedTask;

    private void ShowNavigation(string message) => _navigationStatus = message;

    private async Task SaveAsync()
    {
        _saveFailed = true;
        _status = "Saving member data locally...";
        await Autosave.SaveAsync(_stop.Token);
        _saveFailed = false;
        _status = "Member data saved locally.";
    }

    private Task RunAsync(Func<Task> action)
    {
        if (_busy || _stop.IsCancellationRequested) return Task.CompletedTask;
        _busy = true;
        _error = null;
        return _operation = ExecuteAsync(action);
    }

    private async Task ExecuteAsync(Func<Task> action)
    {
        try { await action(); }
        catch (CensusCsvError exception)
        {
            Logger.LogWarning("Census import rejected: {FailureType}.", exception.GetType().Name);
            _error = exception.Message;
            _status = "Census import failed; member data was not changed.";
        }
        catch (Exception exception) when (
            exception is AutosaveException or DbException or IOException or InvalidOperationException)
        {
            Logger.LogError(exception, "Member workflow operation failed.");
            _error = _saveFailed
                ? "Local save failed. Changes may not be protected; retry before closing."
                : "The member operation failed. Check the input and retry.";
            _status = _saveFailed ? "Local save FAILED." : "Member operation failed.";
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Member workflow cancelled with the page.");
        }
        finally { _busy = false; }
    }

    public async ValueTask DisposeAsync()
    {
        _guardRegistration?.Dispose();
        await _stop.CancelAsync();
        if (_operation is not null) await _operation;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Autosave.ReleaseAsync(timeout.Token);
        }
        catch (AutosaveException exception)
        {
            Logger.LogWarning(exception, "Member autosave lease will expire automatically.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogWarning("Member autosave lease release timed out.");
        }
        finally { _stop.Dispose(); }
    }
}
