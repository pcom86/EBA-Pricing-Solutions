#nullable enable

using System.Globalization;

namespace TenderTool.Infrastructure.Products;

internal sealed class ReferenceParquetRow(IReadOnlyDictionary<string, string?> values)
{
    public string? Optional(string column) => values.TryGetValue(column, out var value)
        ? value : throw new InvalidDataException($"Local reference data is missing column '{column}'.");

    public string Required(string column) => Optional(column) is { } value && !string.IsNullOrWhiteSpace(value)
        ? value : throw new InvalidDataException($"Local reference data has an empty required '{column}' value.");

    public int Integer(string column) =>
        int.TryParse(Required(column), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value : throw new InvalidDataException($"Local reference data has an invalid '{column}' integer.");

    public bool Boolean(string column) => bool.TryParse(Required(column), out var value)
        ? value : throw new InvalidDataException($"Local reference data has an invalid '{column}' boolean.");
}
