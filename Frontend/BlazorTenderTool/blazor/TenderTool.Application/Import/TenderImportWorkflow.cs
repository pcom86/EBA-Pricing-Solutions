#nullable enable

using System.Text;
using TenderTool.Application.Persistence;
using TenderTool.Application.Progress;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;

namespace TenderTool.Application.Import;

public sealed class TenderImportWorkflow(
    ProductRegistry products,
    TimeProvider clock,
    ProgressFileLimits limits,
    LocalAutosaveSession autosave)
{
    public async Task<TenderImportResult> ImportAsync(
        Stream source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var text = await ReadUtf8Async(source, cancellationToken);
        var importer = new TenderImporter(products, clock);
        var result = importer.ImportTenderJson(text);
        var candidate = new AppState(products);
        TenderImporter.ApplySchemeAndQuotes(candidate, result);
        cancellationToken.ThrowIfCancellationRequested();
        await autosave.ReplaceAsync(candidate, cancellationToken);
        return result;
    }

    public async Task ApplyAssignmentsAsync(
        TenderImportResult import,
        TenderQuoteAssignments assignments,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(assignments);
        cancellationToken.ThrowIfCancellationRequested();

        var candidate = new AppState(products);
        TenderImporter.ApplySchemeAndQuotes(candidate, import);
        ValidateAssignments(import, assignments, candidate.Quotes.Count);
        new TenderImporter(products, clock).ApplyQuoteAssignments(candidate, import, assignments);
        cancellationToken.ThrowIfCancellationRequested();
        await autosave.ReplaceAsync(candidate, cancellationToken);
    }

    private void ValidateAssignments(
        TenderImportResult import,
        TenderQuoteAssignments assignments,
        int quoteCount)
    {
        ArgumentNullException.ThrowIfNull(import.Allocations);
        ArgumentNullException.ThrowIfNull(assignments.SlotByQuote);
        ArgumentNullException.ThrowIfNull(assignments.VariantByQuote);

        if (import.Allocations.Count == 0)
        {
            throw new TenderImportException("There are no recognized tender allocations to assign.");
        }

        if (assignments.SlotCount is < 1 or > Constants.MAX_CATEGORIES)
        {
            throw new TenderImportException(
                $"The category slot count must be between 1 and {Constants.MAX_CATEGORIES}.");
        }

        if (assignments.SlotByQuote.Count != quoteCount
            || assignments.VariantByQuote.Count != quoteCount)
        {
            throw new TenderImportException("The assignment must contain one row for every imported quote.");
        }

        var allocationCount = import.Allocations.Count;
        var allocatedProducts = import.Allocations
            .Select(allocation => allocation.Code)
            .ToHashSet(StringComparer.Ordinal);

        for (var quoteIndex = 0; quoteIndex < quoteCount; quoteIndex++)
        {
            ValidateSlots(assignments.SlotByQuote[quoteIndex], allocationCount, assignments.SlotCount);
            ValidateVariants(
                assignments.VariantByQuote[quoteIndex],
                allocatedProducts,
                import.Allocations);
        }
    }

    private static void ValidateSlots(
        IReadOnlyList<int?>? slots,
        int allocationCount,
        int slotCount)
    {
        if (slots is null || slots.Count != allocationCount)
        {
            throw new TenderImportException(
                "Each quote must provide one slot or exclusion for every recognized allocation.");
        }

        if (slots.Any(slot => slot is int value && (value < 0 || value >= slotCount)))
        {
            throw new TenderImportException("An allocation references a category slot outside the selected range.");
        }
    }

    private void ValidateVariants(
        IReadOnlyDictionary<string, string>? variants,
        IReadOnlySet<string> allocatedProducts,
        IReadOnlyList<TenderAllocation> allocations)
    {
        if (variants is null)
        {
            throw new TenderImportException("Each quote must provide a valid product-variant selection map.");
        }

        foreach (var (code, key) in variants)
        {
            var product = products.Get(code);
            if (!allocatedProducts.Contains(code)
                || product is null
                || !product.HasVariants()
                || product.Variant(key) is null)
            {
                throw new TenderImportException(
                    $"The assignment contains an unregistered variant selection for product '{code}' ('{key}').");
            }
        }

        foreach (var allocation in allocations)
        {
            var product = products.Get(allocation.Code);
            if (product is null)
            {
                throw new TenderImportException("The tender contains an allocation for an unregistered product.");
            }

            var variant = variants.TryGetValue(allocation.Code, out var selectedVariant)
                ? selectedVariant
                : allocation.Variant;
            if ((product.HasVariants() || variant is not null)
                && product.Variant(variant) is null)
            {
                throw new TenderImportException(
                    $"The assignment contains an unregistered variant selection for product '{allocation.Code}'.");
            }
        }
    }

    private async Task<string> ReadUtf8Async(Stream source, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        while (true)
        {
            var count = await source.ReadAsync(chunk, cancellationToken);
            if (count == 0) break;
            if (buffer.Length + count > limits.MaximumUploadBytes)
                throw new TenderImportException("The selected file exceeds the configured upload limit.");
            await buffer.WriteAsync(chunk.AsMemory(0, count), cancellationToken);
        }
        try
        {
            var text = new UTF8Encoding(false, true).GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
            return text.StartsWith('\uFEFF') ? text[1..] : text;
        }
        catch (DecoderFallbackException exception)
        {
            throw new TenderImportException("The selected file is not valid UTF-8. Re-save it as UTF-8 and retry.", exception);
        }
    }
}
