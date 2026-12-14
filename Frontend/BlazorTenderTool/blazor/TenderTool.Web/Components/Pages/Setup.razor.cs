#nullable enable

using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Web.Navigation;

namespace TenderTool.Web.Components.Pages;

public partial class Setup : IAsyncDisposable
{
    private const string LockedAllocationMessage =
        "Allocated from the tender. To remove it, use “Re-allocate categories” on the Summary and un-assign it there.";

    private static readonly Regex FlagSuffix = new(
        @"[\s\u001c-\u001f]*\(\d+\)[\s\u001c-\u001f]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    [Inject] private AppState State { get; set; } = default!;
    [Inject] private QuoteService QuoteService { get; set; } = default!;
    [Inject] private ProductRegistry Products { get; set; } = default!;
    [Inject] private LocalAutosaveSession Autosave { get; set; } = default!;
    [Inject] private ILogger<Setup> Logger { get; set; } = default!;
    [Inject] private EditorNavigationGuard NavigationGuard { get; set; } = default!;
    [Inject] private EditorInputCommitter InputCommitter { get; set; } = default!;
    [Inject] private ShellStateNotifier ShellState { get; set; } = default!;

    private readonly CancellationTokenSource _stop = new();
    private Task? _operation;
    private IDisposable? _guardRegistration;
    private readonly Dictionary<int, string> _pendingCategoryNames = [];
    private string? _pendingCategoryCount;
    private string? _categoryCountError;
    private int _categoryCount;
    private int _variantRenderVersion;
    private bool _busy;
    private bool _dirty;
    private bool _saveFailed;
    private string? _error;
    private string _saveStatus = "Setup changes have not been saved from this page yet.";
    private long _operationSequence;
    private int MaximumCategories => Constants.MAX_CATEGORIES;

    protected override void OnInitialized()
    {
        _categoryCount = Math.Max(1, State.Categories.Count);
        _guardRegistration = NavigationGuard.Register(PrepareToLeaveAsync);
    }

    private Task<bool> PrepareToLeaveAsync() => InputCommitter.PrepareToLeaveAsync(
        InvokeAsync, () => _operation, CanLeave, CommitPendingInputsAsync);

    private string CategoryCountInput =>
        _pendingCategoryCount ?? _categoryCount.ToString(CultureInfo.InvariantCulture);

    private string CategoryNameInput(Category category) =>
        _pendingCategoryNames.TryGetValue(category.Id.Value, out var value) ? value : category.Name;

    private Task StageCategoryCountAsync(ChangeEventArgs args)
    {
        _pendingCategoryCount = args.Value?.ToString() ?? string.Empty;
        return Task.CompletedTask;
    }

    private Task StageCategoryNameAsync(int code, ChangeEventArgs args)
    {
        _pendingCategoryNames[code] = args.Value?.ToString() ?? string.Empty;
        return Task.CompletedTask;
    }

    private Task ChangeCategoryCountAsync(ChangeEventArgs args) => RunAsync(async () =>
    {
        if (!int.TryParse(
                args.Value?.ToString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var requestedCount))
        {
            _error = "Enter a whole number for the category count.";
            _categoryCountError = _error;
            _saveStatus = "The category count was not changed.";
            return;
        }

        _categoryCountError = null;
        _categoryCount = Math.Clamp(requestedCount, 1, MaximumCategories);
        State.SetCategoryCount(_categoryCount);
        _pendingCategoryCount = null;
        _dirty = true;
        await SaveChangesAsync();
    });

    private Task RenameCategoryAsync(int code, ChangeEventArgs args) => RunAsync(async () =>
    {
        if (!State.RenameCategory(code, NameOnly(args.Value?.ToString() ?? string.Empty)))
        {
            _error = "The selected category no longer exists. Reload Setup and retry.";
            _saveStatus = "The category name was not changed.";
            return;
        }

        _pendingCategoryNames.Remove(code);
        _dirty = true;
        await SaveChangesAsync();
    });

    private async Task CommitPendingInputsAsync()
    {
        if (_pendingCategoryCount is { } countText)
        {
            if (!int.TryParse(countText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var requestedCount))
            {
                _error = "Enter a whole number for the category count.";
                _categoryCountError = _error;
                _saveStatus = "The category count was not changed.";
                return;
            }

            _categoryCountError = null;
            _categoryCount = Math.Clamp(requestedCount, 1, MaximumCategories);
            State.SetCategoryCount(_categoryCount);
            _pendingCategoryCount = null;
            _dirty = true;
        }

        foreach (var (code, name) in _pendingCategoryNames.ToArray())
        {
            if (!State.RenameCategory(code, NameOnly(name)))
            {
                _error = "The selected category no longer exists. Reload Setup and retry.";
                _saveStatus = "The category name was not changed.";
                return;
            }

            _pendingCategoryNames.Remove(code);
            _dirty = true;
        }

        if (_dirty) await RunAsync(SaveChangesAsync);
    }

    private bool CanLeave() =>
        !_stop.IsCancellationRequested && !_busy && !_saveFailed && _error is null;

    private async Task SwitchQuoteAsync(int index)
    {
        if (!await NavigationGuard.CanLeaveAsync())
        {
            return;
        }

        await RunAsync(async () =>
        {
            var result = QuoteService.TrySwitchQuote(index);
            if (!result.Succeeded)
            {
                _error = result.Error;
                _saveStatus = "The active quote was not changed.";
                return;
            }

            await SaveChangesAsync();
        });
    }

    private Task SetAllocationAsync(
        string productCode,
        CategoryId categoryId,
        ChangeEventArgs args) => RunAsync(async () =>
    {
        var quote = QuoteService.ActiveQuote;
        if (quote.IsLocked(productCode, categoryId)
            || !ProductAvailability.ProductAvailable(quote, productCode))
        {
            return;
        }

        var allocated = args.Value is true;
        if (quote.IsAllocated(productCode, categoryId) == allocated)
        {
            return;
        }

        quote.SetAllocated(productCode, categoryId, allocated);
        ShellState.NotifyChanged();
        await SaveChangesAsync();
    });

    private Task SetVariantAsync(Product product, ChangeEventArgs args) => RunAsync(async () =>
    {
        var quote = QuoteService.ActiveQuote;
        var key = args.Value?.ToString();
        if (product.Variant(key) is null
            || !ProductAvailability.VariantAvailable(quote, product.Code, key))
        {
            _variantRenderVersion++;
            return;
        }

        quote.SetVariant(product.Code, key);
        await SaveChangesAsync();
    });

    private Task HandlePremiumRefundChangedAsync(PremiumRefund updated) => RunAsync(async () =>
    {
        QuoteService.ActiveQuote.PremiumRefund = updated;
        await SaveChangesAsync();
    });

    private static string? DisplayedVariant(Quote quote, Product product)
    {
        var saved = quote.VariantOf(product.Code);
        return product.Variant(saved)?.Key ?? product.DefaultVariant();
    }

    private Task RetrySaveAsync() => RunAsync(SaveChangesAsync);

    private async Task SaveChangesAsync()
    {
        _saveStatus = "Saving Setup changes...";
        _saveFailed = true;
        await Autosave.SaveAsync(_stop.Token);

        if (Autosave.Current is not { } entry)
        {
            throw new InvalidOperationException("The local save did not return a saved workspace.");
        }

        _saveFailed = false;
        _dirty = false;
        _saveStatus = $"Saved locally at {entry.SavedAt.ToLocalTime():T}.";
    }

    private Task RunAsync(Func<Task> action)
    {
        if (_stop.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        var previous = _operation;
        var operationSequence = ++_operationSequence;
        _busy = true;
        return _operation = RunOperationAsync(previous, action, operationSequence);
    }

    private async Task RunOperationAsync(
        Task? previous,
        Func<Task> action,
        long operationSequence)
    {
        try
        {
            if (previous is not null)
            {
                await previous;
            }

            if (!_stop.IsCancellationRequested)
            {
                _error = null;
                await action();
            }
        }
        catch (Exception exception) when (
            exception is AutosaveException or DbException or IOException or InvalidOperationException)
        {
            Logger.LogError(exception, "Setup local autosave failed.");
            _error = "Local save failed. Changes may not be protected. Retry local save before closing.";
            _saveStatus = "Local save FAILED.";
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Setup operation cancelled with the page.");
        }
        finally
        {
            if (operationSequence == _operationSequence)
            {
                _busy = false;
            }
        }
    }

    private static string NameOnly(string value)
    {
        var withoutFlag = FlagSuffix.Replace(value, string.Empty);
        var start = 0;
        var end = withoutFlag.Length;
        while (start < end && IsPythonWhitespace(withoutFlag[start]))
        {
            start++;
        }

        while (end > start && IsPythonWhitespace(withoutFlag[end - 1]))
        {
            end--;
        }

        return withoutFlag[start..end];
    }

    private static bool IsPythonWhitespace(char value) =>
        char.IsWhiteSpace(value) || value is >= '\u001c' and <= '\u001f';

    private static string CategoryFallback(Category category) =>
        string.IsNullOrEmpty(category.Name)
            ? $"Category {category.Id.Value}"
            : category.Name;

    private static string CategoryLabel(Category category) =>
        $"{CategoryFallback(category)} ({category.Id.Value})";

    private static string AllocationLabel(Product product, Category category) =>
        $"{product.Name} in {CategoryLabel(category)}";

    private static string ProductReasonId(string productCode) =>
        $"availability-reason-{productCode}";

    private static string VariantReasonId(string productCode) =>
        $"variant-reason-{productCode}";

    private static string NameInputId(int code) =>
        $"category-name-{code}";

    public async ValueTask DisposeAsync()
    {
        _guardRegistration?.Dispose();
        await _stop.CancelAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Autosave.ReleaseAsync(timeout.Token);
        }
        catch (AutosaveException exception)
        {
            Logger.LogWarning(exception, "Setup autosave lease will expire automatically.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogWarning("Setup autosave lease release timed out.");
        }
        finally
        {
            _stop.Dispose();
        }
    }
}
