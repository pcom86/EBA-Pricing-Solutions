#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Categories;

namespace TenderTool.Application.Import;

public sealed record TenderQuoteAssignments
{
    public required int SlotCount { get; init; }

    public required IReadOnlyList<IReadOnlyList<int?>> SlotByQuote { get; init; }

    public required IReadOnlyList<IReadOnlyDictionary<string, string>> VariantByQuote { get; init; }

    public static TenderQuoteAssignments FromImport(
        TenderImportResult import,
        int quoteCount)
    {
        ArgumentNullException.ThrowIfNull(import);
        var indexByName = import.CategoryNames
            .Select((name, index) => (name, index))
            .ToDictionary(item => item.name, item => item.index, StringComparer.Ordinal);
        var variants = SuggestedTenderAssignment.FromImport(import).VariantOfProduct;
        var slotRows = new List<IReadOnlyList<int?>>();
        var variantRows = new List<IReadOnlyDictionary<string, string>>();

        for (var quoteIndex = 0; quoteIndex < quoteCount; quoteIndex++)
        {
            var quoteNumber = quoteIndex + 1;
            slotRows.Add(import.Allocations.Select(allocation =>
                allocation.QuoteIds.Count == 0
                    || allocation.QuoteIds.Contains(quoteNumber)
                        ? indexByName.TryGetValue(allocation.CategoryName, out var slot)
                            ? (int?)slot
                            : null
                        : null).ToArray());
            variantRows.Add(new Dictionary<string, string>(
                variants,
                StringComparer.Ordinal));
        }

        return new TenderQuoteAssignments
        {
            SlotCount = import.CategoryNames.Count,
            SlotByQuote = slotRows,
            VariantByQuote = variantRows
        };
    }

    internal IReadOnlyDictionary<int, string> GetSlotNames(
        IReadOnlyList<TenderAllocation> allocations)
    {
        var names = new Dictionary<int, string>();
        foreach (var row in SlotByQuote)
        {
            for (var index = 0; index < row.Count && index < allocations.Count; index++)
            {
                if (row[index] is int slot && !names.ContainsKey(slot))
                {
                    names.Add(slot, allocations[index].CategoryName);
                }
            }
        }

        return names;
    }

    internal JsonObject BuildNameToCode(
        IReadOnlyList<TenderAllocation> allocations,
        IReadOnlyList<CategoryId> slotCodes)
    {
        var nameToCode = new JsonObject();
        foreach (var row in SlotByQuote)
        {
            for (var index = 0; index < row.Count && index < allocations.Count; index++)
            {
                if (row[index] is int slot && slot >= 0 && slot < slotCodes.Count)
                {
                    nameToCode.TryAdd(
                        allocations[index].CategoryName,
                        JsonValue.Create(slotCodes[slot].Value));
                }
            }
        }

        return nameToCode;
    }
}
