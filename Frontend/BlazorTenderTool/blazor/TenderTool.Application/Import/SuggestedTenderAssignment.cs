#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Categories;

namespace TenderTool.Application.Import;

public sealed record SuggestedTenderAssignment
{
    public required int SlotCount { get; init; }

    public required IReadOnlyList<int?> SlotOfTile { get; init; }

    public required IReadOnlyDictionary<string, string> VariantOfProduct { get; init; }

    public static SuggestedTenderAssignment FromImport(TenderImportResult import)
    {
        ArgumentNullException.ThrowIfNull(import);
        var indexByName = import.CategoryNames
            .Select((name, index) => (name, index))
            .ToDictionary(item => item.name, item => item.index, StringComparer.Ordinal);
        var variants = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var allocation in import.Allocations)
        {
            if (!string.IsNullOrEmpty(allocation.Variant))
            {
                variants.TryAdd(allocation.Code, allocation.Variant);
            }
        }

        return new SuggestedTenderAssignment
        {
            SlotCount = import.CategoryNames.Count,
            SlotOfTile = import.Allocations
                .Select(allocation => indexByName.TryGetValue(allocation.CategoryName, out var slot)
                    ? (int?)slot
                    : null)
                .ToArray(),
            VariantOfProduct = variants
        };
    }

    internal IReadOnlyDictionary<int, string> GetSlotNames(
        IReadOnlyList<TenderAllocation> allocations)
    {
        var names = new Dictionary<int, string>();
        for (var index = 0; index < allocations.Count && index < SlotOfTile.Count; index++)
        {
            if (SlotOfTile[index] is int slot && !names.ContainsKey(slot))
            {
                names.Add(slot, allocations[index].CategoryName);
            }
        }

        return names;
    }

    internal JsonObject BuildNameToCode(
        IReadOnlyList<TenderAllocation> allocations,
        IReadOnlyList<CategoryId> slotCodes)
    {
        var nameToCode = new JsonObject();
        for (var index = 0; index < allocations.Count; index++)
        {
            if (index < SlotOfTile.Count
                && SlotOfTile[index] is int slot
                && slot >= 0
                && slot < slotCodes.Count)
            {
                nameToCode.TryAdd(
                    allocations[index].CategoryName,
                    JsonValue.Create(slotCodes[slot].Value));
            }
        }

        return nameToCode;
    }
}
