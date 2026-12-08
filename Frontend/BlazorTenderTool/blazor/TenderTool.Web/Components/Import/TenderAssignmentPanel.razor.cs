#nullable enable

using System.Data.Common;
using System.Globalization;
using Microsoft.AspNetCore.Components;
using TenderTool.Application.Import;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;

namespace TenderTool.Web.Components.Import;

public partial class TenderAssignmentPanel : IAsyncDisposable
{
    [Inject] private TenderImportWorkflow Workflow { get; set; } = default!;
    [Inject] private AppState State { get; set; } = default!;
    [Inject] private ProductRegistry Products { get; set; } = default!;
    [Inject] private ILogger<TenderAssignmentPanel> Logger { get; set; } = default!;
    [Parameter, EditorRequired] public TenderImportResult Import { get; set; } = default!;
    [Parameter] public EventCallback OnApplied { get; set; }
    [Parameter] public EventCallback OnCancelled { get; set; }

    private readonly CancellationTokenSource _stop = new();
    private TenderImportResult? _initializedImport;
    private List<List<int?>> _slotByQuote = [];
    private List<Dictionary<string, string>> _variantByQuote = [];
    private Task? _operation;
    private int _slotCount = 1;
    private bool _busy;
    private bool _retryRequired;
    private string? _error;
    private string? _status;

    private IReadOnlyList<AllocationGroup> Groups =>
        Products.Products
            .Select(product => new AllocationGroup(
                product,
                Import.Allocations
                    .Select((allocation, index) => (Allocation: allocation, Index: index))
                    .Where(item => item.Allocation.Code == product.Code)
                    .Select(item => item.Index)
                    .ToArray()))
            .Where(group => group.AllocationIndexes.Count > 0)
            .ToArray();

    private string ApplyButtonLabel =>
        _retryRequired ? "Retry local save" : "Apply assignments and save";

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_initializedImport, Import))
        {
            return;
        }

        _initializedImport = Import;
        var suggested = TenderImporter.SuggestedQuoteMatrix(Import, State.Quotes.Count);
        _slotCount = Math.Clamp(suggested.SlotCount, 1, Constants.MAX_CATEGORIES);
        _slotByQuote = suggested.SlotByQuote
            .Select(row => row.Select(slot =>
                slot is int value && value < _slotCount ? (int?)value : null).ToList())
            .ToList();
        _variantByQuote = suggested.VariantByQuote
            .Select(row => row.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal))
            .ToList();

        for (var quoteIndex = 0; quoteIndex < _variantByQuote.Count; quoteIndex++)
        {
            foreach (var group in Groups.Where(item => item.Product.HasVariants()))
            {
                if (!_variantByQuote[quoteIndex].TryGetValue(group.Product.Code, out var key)
                    || group.Product.Variant(key) is null)
                {
                    var defaultVariant = group.Product.DefaultVariant();
                    if (defaultVariant is not null)
                    {
                        _variantByQuote[quoteIndex][group.Product.Code] = defaultVariant;
                    }
                }
            }
        }
    }

    private string GetQuoteLabel(int quoteIndex) =>
        quoteIndex < Import.QuoteVariations.Count
            ? Import.QuoteVariations[quoteIndex].Label
            : $"Quote {quoteIndex + 1}";

    private string SlotValue(int allocationIndex, int quoteIndex) =>
        _slotByQuote[quoteIndex][allocationIndex]?.ToString(CultureInfo.InvariantCulture) ?? "";

    private string VariantValue(string productCode, int quoteIndex) =>
        _variantByQuote[quoteIndex].GetValueOrDefault(productCode, "");

    private static string VariantId(string productCode, int quoteIndex) =>
        $"assignment-variant-{quoteIndex}-{productCode.Replace(' ', '-')}";

    private void ChangeSlotCount(ChangeEventArgs args)
    {
        if (!int.TryParse(args.Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)
            || count is < 1 or > Constants.MAX_CATEGORIES)
        {
            _error = $"The category slot count must be between 1 and {Constants.MAX_CATEGORIES}.";
            return;
        }

        if (_slotByQuote.Any(row => row.Any(slot => slot >= count)))
        {
            _error = "Move or exclude assignments using higher slots before reducing the slot count.";
            return;
        }

        _slotCount = count;
        _error = null;
        _retryRequired = false;
    }

    private void ChangeSlot(int allocationIndex, int quoteIndex, ChangeEventArgs args)
    {
        var value = args.Value?.ToString();
        if (string.IsNullOrEmpty(value))
        {
            _slotByQuote[quoteIndex][allocationIndex] = null;
        }
        else if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var slot)
            || slot < 0
            || slot >= _slotCount)
        {
            _error = "Choose a category slot in the selected range or explicitly exclude the product.";
            return;
        }
        else
        {
            _slotByQuote[quoteIndex][allocationIndex] = slot;
        }

        _error = null;
        _retryRequired = false;
    }

    private void ChangeVariant(string productCode, int quoteIndex, ChangeEventArgs args)
    {
        var variant = args.Value?.ToString();
        var product = Products.Get(productCode);
        if (product is null || variant is null || product.Variant(variant) is null)
        {
            _error = "Choose a registered variant for this product.";
            return;
        }

        _variantByQuote[quoteIndex][productCode] = variant;
        _error = null;
        _retryRequired = false;
    }

    private Task ApplyAsync()
    {
        if (_busy || _stop.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        _busy = true;
        _error = null;
        _status = "Validating and saving the assignment locally...";
        _operation = ApplyCoreAsync();
        return _operation;
    }

    private async Task ApplyCoreAsync()
    {
        var saved = false;
        try
        {
            await Workflow.ApplyAssignmentsAsync(Import, CreateAssignments(), _stop.Token);
            saved = true;
            _retryRequired = false;
            await OnApplied.InvokeAsync();
            _status = "Assignment applied and saved locally.";
        }
        catch (TenderImportException exception)
        {
            Logger.LogWarning("Tender assignment rejected ({FailureType}).", exception.GetType().Name);
            _error = exception.Message;
            _status = "Assignment was not applied; correct the selections and try again.";
        }
        catch (Exception exception) when (
            exception is AutosaveException or DbException or IOException or InvalidOperationException
                or FormatException or OverflowException)
        {
            Logger.LogWarning("Tender assignment operation failed ({FailureType}).", exception.GetType().Name);
            _retryRequired = !saved;
            _error = saved
                ? "The assignment was saved, but the dashboard could not refresh."
                : "Assignment was not persisted; the imported tender is unchanged. Retry the local save.";
            _status = saved ? "Assignment saved locally." : "Assignment failed; imported state remains unchanged.";
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Tender assignment cancelled with the page.");
        }
        finally
        {
            _busy = false;
        }
    }

    private TenderQuoteAssignments CreateAssignments() => new()
    {
        SlotCount = _slotCount,
        SlotByQuote = _slotByQuote
            .Select(row => (IReadOnlyList<int?>)row.ToArray())
            .ToArray(),
        VariantByQuote = _variantByQuote
            .Select(row => (IReadOnlyDictionary<string, string>)
                row.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal))
            .ToArray()
    };

    private async Task CancelAsync()
    {
        if (!_busy)
        {
            await OnCancelled.InvokeAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        if (_operation is not null)
        {
            await _operation;
        }

        _stop.Dispose();
    }

    private sealed record AllocationGroup(Product Product, IReadOnlyList<int> AllocationIndexes);
}
