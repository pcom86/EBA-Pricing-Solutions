#nullable enable

using System.Data.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Web.Navigation;

namespace TenderTool.Web.Components.Layout;

public partial class QuoteBar
{
    [Inject] private QuoteService Quotes { get; set; } = default!;
    [Inject] private LocalAutosaveSession Autosave { get; set; } = default!;
    [Inject] private EditorNavigationGuard NavigationGuard { get; set; } = default!;
    [Inject] private ShellStateNotifier ShellState { get; set; } = default!;
    [Inject] private ILogger<QuoteBar> Logger { get; set; } = default!;

    private bool _busy;
    private bool _showPortDialog;
    private bool _showRenameDialog;
    private bool _showDeleteDialog;
    private string _quoteName = string.Empty;
    private string _status = string.Empty;
    private string? _error;

    private Task SwitchQuoteAsync(int index) => RunAsync(async () =>
    {
        if (!await PrepareEditorAsync()) return;

        var result = Quotes.TrySwitchQuote(index);
        if (!result.Succeeded)
        {
            _error = result.Error;
            return;
        }

        await PersistAsync("Active quote changed.", quoteContextChanged: true);
    });

    private void OpenPortDialog()
    {
        _error = null;
        _showPortDialog = Quotes.CanAddQuote;
    }

    private Task CreatePortedQuote((int? BenefitsFromIndex, int? MembersFromIndex) sources) =>
        RunAsync(async () =>
        {
            if (!await PrepareEditorAsync()) return;

            var result = Quotes.TryAddPortedQuote(
                sources.BenefitsFromIndex,
                sources.MembersFromIndex);
            if (!result.Succeeded)
            {
                _error = result.Error;
                return;
            }

            _showPortDialog = false;
            await PersistAsync("New quote created.", quoteContextChanged: true);
        });

    private void ClosePortDialog() => _showPortDialog = false;

    private void OpenRenameDialog()
    {
        _quoteName = Quotes.ActiveQuote.Name;
        _showRenameDialog = true;
        _error = null;
    }

    private void CloseRenameDialog() => _showRenameDialog = false;

    private Task RenameQuoteAsync() => RunAsync(async () =>
    {
        if (!await PrepareEditorAsync()) return;

        var result = Quotes.TryRenameActiveQuote(_quoteName);
        if (!result.Succeeded)
        {
            _error = result.Error;
            return;
        }

        _showRenameDialog = false;
        await PersistAsync("Quote renamed.", quoteContextChanged: false);
    });

    private void OpenDeleteDialog()
    {
        _error = null;
        _showDeleteDialog = Quotes.Quotes.Count > 1;
    }

    private void CloseDeleteDialog() => _showDeleteDialog = false;

    private Task DeleteQuoteAsync() => RunAsync(async () =>
    {
        if (!await PrepareEditorAsync()) return;

        var result = Quotes.TryDeleteQuote(Quotes.ActiveIndex);
        if (!result.Succeeded)
        {
            _error = result.Error;
            return;
        }

        _showDeleteDialog = false;
        await PersistAsync("Quote deleted.", quoteContextChanged: true);
    });

    private Task HandleRenameKeyDown(KeyboardEventArgs args) =>
        args.Key == "Escape" ? CloseRenameAsync() : Task.CompletedTask;

    private Task HandleDeleteKeyDown(KeyboardEventArgs args) =>
        args.Key == "Escape" ? CloseDeleteAsync() : Task.CompletedTask;

    private Task CloseRenameAsync()
    {
        CloseRenameDialog();
        return Task.CompletedTask;
    }

    private Task CloseDeleteAsync()
    {
        CloseDeleteDialog();
        return Task.CompletedTask;
    }

    private async Task<bool> PrepareEditorAsync()
    {
        var canLeave = await NavigationGuard.CanLeaveAsync();
        if (!canLeave)
        {
            _error = "The quote action was canceled because the active editor has invalid or unsaved input.";
        }

        return canLeave;
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;

        _busy = true;
        _error = null;
        try
        {
            await action();
        }
        catch (Exception exception) when (
            exception is AutosaveException or DbException or IOException or InvalidOperationException)
        {
            Logger.LogError(exception, "Quote shell operation failed.");
            _error = "The quote operation could not be completed or saved locally. Retry before closing.";
            _status = "No successful local save is confirmed.";
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task PersistAsync(string successMessage, bool quoteContextChanged)
    {
        try
        {
            await Autosave.SaveAsync();
            var savedAt = Autosave.Current?.SavedAt.ToLocalTime().ToString("T");
            _status = savedAt is null
                ? successMessage
                : $"{successMessage} Saved locally at {savedAt}.";
        }
        catch (Exception exception) when (
            exception is AutosaveException or DbException or IOException or InvalidOperationException)
        {
            Logger.LogError(exception, "Quote state changed but its local save failed.");
            _error = "The quote changed, but the local save failed. Retry local save before closing.";
            _status = "The quote change is not confirmed as saved.";
        }
        finally
        {
            if (quoteContextChanged) ShellState.NotifyQuoteContextChanged();
            else ShellState.NotifyChanged();
        }
    }
}
