#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Import;

internal static class TenderAssignmentApplier
{
    internal sealed record AssignmentOptions(
        bool CreateSlots,
        IReadOnlyList<Quote>? Quotes);

    private sealed record ApplyContext(
        IReadOnlyList<TenderAllocation> Allocations,
        IReadOnlyList<CategoryId> SlotCodes,
        IReadOnlySet<string> ProductsInPlay,
        ProductRegistry Products);

    internal static void Apply(
        AppState state,
        TenderImportResult import,
        SuggestedTenderAssignment assignment,
        ProductRegistry products,
        AssignmentOptions options)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(assignment);
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(options);

        var slotNames = assignment.GetSlotNames(import.Allocations);
        var slotCodes = options.CreateSlots
            ? RebuildCategorySpine(state.Categories, assignment.SlotCount, slotNames)
            : RenameExistingSlots(state.Categories, slotNames);
        var context = new ApplyContext(
            import.Allocations,
            slotCodes,
            ProductCodes(import.Allocations),
            products);
        foreach (var quote in options.Quotes ?? state.Quotes)
        {
            ApplySingleQuote(quote, assignment, context);
        }

        SetSummary(state, assignment.BuildNameToCode(import.Allocations, slotCodes));
    }

    private static void ApplySingleQuote(
        Quote quote,
        SuggestedTenderAssignment assignment,
        ApplyContext context)
    {
        ClearProductAssignments(quote, context.ProductsInPlay);
        for (var index = 0; index < context.Allocations.Count; index++)
        {
            if (TryGetSlot(assignment.SlotOfTile, index, context.SlotCodes.Count, out var slot))
            {
                ApplyAllocation(
                    quote,
                    context.Allocations[index],
                    context.SlotCodes[slot],
                    assignment.VariantOfProduct,
                    context.Products);
            }
        }
    }

    internal static void ApplyQuoteMatrix(
        AppState state,
        TenderImportResult import,
        TenderQuoteAssignments assignments,
        ProductRegistry products)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(assignments);
        ArgumentNullException.ThrowIfNull(products);

        var slotCodes = RebuildCategorySpine(
            state.Categories,
            assignments.SlotCount,
            assignments.GetSlotNames(import.Allocations));
        var context = new ApplyContext(
            import.Allocations,
            slotCodes,
            ProductCodes(import.Allocations),
            products);

        for (var quoteIndex = 0; quoteIndex < state.Quotes.Count; quoteIndex++)
        {
            var row = quoteIndex < assignments.SlotByQuote.Count
                ? assignments.SlotByQuote[quoteIndex]
                : [];
            var variants = quoteIndex < assignments.VariantByQuote.Count
                ? assignments.VariantByQuote[quoteIndex]
                : EmptyVariants;
            ApplyMatrixQuote(state.Quotes[quoteIndex], row, variants, context);
        }

        SetSummary(state, assignments.BuildNameToCode(import.Allocations, slotCodes));
    }

    private static void ApplyMatrixQuote(
        Quote quote,
        IReadOnlyList<int?> slots,
        IReadOnlyDictionary<string, string> variants,
        ApplyContext context)
    {
        ClearLocks(quote, context.Products);
        ClearProductAssignments(quote, context.ProductsInPlay);
        for (var index = 0; index < context.Allocations.Count; index++)
        {
            if (!TryGetSlot(slots, index, context.SlotCodes.Count, out var slot))
            {
                continue;
            }

            var allocation = context.Allocations[index];
            ApplyAllocation(quote, allocation, context.SlotCodes[slot], variants, context.Products);
            quote.SetLocked(allocation.Code, context.SlotCodes[slot], true);
        }
    }

    private static IReadOnlyDictionary<string, string> EmptyVariants { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    private static IReadOnlySet<string> ProductCodes(
        IReadOnlyList<TenderAllocation> allocations) =>
            allocations.Select(allocation => allocation.Code)
                .ToHashSet(StringComparer.Ordinal);

    private static void SetSummary(AppState state, JsonObject nameToCode)
    {
        if (state.Summary is not null)
        {
            state.Summary["name_to_code"] = nameToCode;
        }
    }

    private static IReadOnlyList<CategoryId> RebuildCategorySpine(
        CategorySet categories,
        int slotCount,
        IReadOnlyDictionary<int, string> slotNames)
    {
        foreach (var categoryId in categories.Codes)
        {
            categories.Remove(categoryId);
        }

        for (var slot = 0; slot < slotCount; slot++)
        {
            var name = slotNames.TryGetValue(slot, out var categoryName)
                && !string.IsNullOrEmpty(categoryName)
                    ? categoryName
                    : $"Category {slot + 1}";
            categories.Add(name);
        }

        return categories.Codes;
    }

    private static IReadOnlyList<CategoryId> RenameExistingSlots(
        CategorySet categories,
        IReadOnlyDictionary<int, string> slotNames)
    {
        var slotCodes = categories.Codes;
        foreach (var (slot, name) in slotNames)
        {
            if (slot >= 0 && slot < slotCodes.Count)
            {
                categories.Rename(slotCodes[slot], name);
            }
        }

        return slotCodes;
    }

    private static bool TryGetSlot(
        IReadOnlyList<int?> slots,
        int index,
        int slotCount,
        out int slot)
    {
        slot = 0;
        if (index >= slots.Count || slots[index] is not int assignedSlot
            || assignedSlot < 0 || assignedSlot >= slotCount)
        {
            return false;
        }

        slot = assignedSlot;
        return true;
    }

    private static void ClearProductAssignments(
        Quote quote,
        IReadOnlySet<string> productsInPlay)
    {
        foreach (var code in productsInPlay)
        {
            foreach (var categoryId in quote.CategoryState
                         .AllocatedCategoriesFor(code)
                         .ToArray())
            {
                quote.SetAllocated(code, categoryId, false);
            }

            quote.ProductBenefits.Remove(code);
        }
    }

    private static void ClearLocks(Quote quote, ProductRegistry products)
    {
        var productCodes = products.Products
            .Select(product => product.Code)
            .Concat(quote.CategoryState.AllocatedProductCodes)
            .Distinct(StringComparer.Ordinal);
        foreach (var code in productCodes)
        {
            foreach (var categoryId in quote.CategoryState.LockedCategoriesFor(code))
            {
                quote.SetLocked(code, categoryId, false);
            }
        }
    }

    private static void ApplyAllocation(
        Quote quote,
        TenderAllocation allocation,
        CategoryId categoryId,
        IReadOnlyDictionary<string, string> variants,
        ProductRegistry products)
    {
        var variant = variants.TryGetValue(allocation.Code, out var overrideVariant)
            && !string.IsNullOrEmpty(overrideVariant)
                ? overrideVariant
                : allocation.Variant;
        if (!string.IsNullOrEmpty(variant))
        {
            quote.SetVariant(allocation.Code, variant);
        }

        quote.SetAllocated(allocation.Code, categoryId, true);
        var product = products.Get(allocation.Code)
            ?? throw new InvalidOperationException(
                $"Imported product '{allocation.Code}' is not registered.");
        var benefit = product.FromTile(allocation.Fields);
        if (benefit.HasVariantField && !string.IsNullOrEmpty(variant))
        {
            benefit.Variant = variant;
        }

        quote.SetBenefit(allocation.Code, categoryId, benefit);
        if (allocation.Detail is not null)
        {
            quote.Benefits.SetBenefitDetail(
                allocation.Code,
                categoryId,
                allocation.Detail.Copy());
        }
    }
}
