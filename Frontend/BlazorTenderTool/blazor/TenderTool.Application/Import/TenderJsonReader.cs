#nullable enable

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TenderTool.Application.Import;

public static class TenderJsonReader
{
    public static JsonObject ParseRoot(string text)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text);
        }
        catch (JsonException exception)
        {
            throw new TenderImportException(
                $"Could not parse JSON: {exception.Message}",
                exception);
        }

        return root as JsonObject
            ?? throw new TenderImportException("Top-level JSON must be an object.");
    }

    public static JsonNode? Get(JsonObject? value, params string[] path)
    {
        JsonNode? current = value;
        foreach (var segment in path)
        {
            if (current is not JsonObject currentObject
                || !currentObject.TryGetPropertyValue(segment, out current))
            {
                return null;
            }
        }

        return current;
    }

    public static JsonObject Mapping(JsonNode? value, string where)
    {
        if (value is null
            || IsEmptyString(value)
            || value is JsonArray { Count: 0 })
        {
            return [];
        }

        return value as JsonObject
            ?? throw new TenderImportException(
                $"'{where}' must be a JSON object, but it is {JsonType(value)}.");
    }

    public static IReadOnlyList<JsonObject> ListOfMappings(
        JsonNode? value,
        string where)
    {
        if (value is null || IsEmptyString(value) || value is JsonObject { Count: 0 })
        {
            return [];
        }

        if (value is not JsonArray array)
        {
            throw new TenderImportException(
                $"'{where}' must be a JSON array, but it is {JsonType(value)}.");
        }

        var invalidCount = array.Count(item => item is not JsonObject);
        if (invalidCount > 0)
        {
            var firstInvalid = array.ToList().FindIndex(item => item is not JsonObject);
            var extra = invalidCount > 1
                ? $" ({invalidCount} invalid entries in total)"
                : string.Empty;
            throw new TenderImportException(
                $"Every entry of '{where}' must be a JSON object; entry #{firstInvalid + 1} "
                + $"is {JsonType(array[firstInvalid])}{extra}.");
        }

        return array.Select(item => (JsonObject)item!).ToArray();
    }

    public static JsonArray ListOfAny(JsonNode? value, string where)
    {
        if (value is null || IsEmptyString(value) || value is JsonObject { Count: 0 })
        {
            return [];
        }

        if (value is JsonValue scalar && scalar.GetValueKind() == JsonValueKind.String)
        {
            return new JsonArray(JsonValue.Create(scalar.GetValue<string>()));
        }

        if (value is not JsonArray array)
        {
            throw new TenderImportException(
                $"'{where}' must be a JSON array, but it is {JsonType(value)}.");
        }

        return new JsonArray(array.Select(item => item?.DeepClone()).ToArray());
    }

    public static IReadOnlyList<BigInteger> QuoteIds(JsonNode? value, string where)
    {
        if (value is null || IsEmptyString(value))
        {
            return [];
        }

        var items = GetQuoteIdItems(value);
        var result = new List<BigInteger>();
        var seen = new HashSet<BigInteger>();
        foreach (var item in items)
        {
            if (!TryGetQuoteNumber(item, out var number) || number < BigInteger.One)
            {
                throw new TenderImportException(
                    $"'{where}' must contain quote numbers (1, 2, ...); got {PythonRepr(item)}.");
            }

            if (seen.Add(number))
            {
                result.Add(number);
            }
        }

        return result;
    }

    public static IReadOnlyList<TenderTile> ValidatedTiles(JsonNode? value)
    {
        var tiles = ListOfMappings(value, "category_tiles");
        var result = new List<TenderTile>(tiles.Count);
        for (var index = 0; index < tiles.Count; index++)
        {
            var tile = tiles[index];
            var product = Get(tile, "product");
            if (product is not null && JsonType(product) != "a string")
            {
                throw new TenderImportException(
                    $"category_tiles entry #{index + 1}: 'product' must be text, "
                    + $"but it is {JsonType(product)}.");
            }

            var fields = Mapping(
                Get(tile, "fields"),
                $"category_tiles[{index + 1}].fields");
            var quoteIds = tile.ContainsKey("suggested_quote_ids")
                ? QuoteIds(tile["suggested_quote_ids"], $"category_tiles[{index + 1}].suggested_quote_ids")
                : Array.Empty<BigInteger>();
            var values = (JsonObject)tile.DeepClone();
            if (tile.ContainsKey("suggested_quote_ids"))
            {
                values["suggested_quote_ids"] = ToJsonArray(quoteIds);
            }

            result.Add(new TenderTile
            {
                Values = values,
                Fields = fields,
                Product = product,
                CategoryName = Get(tile, "category_name"),
                SuggestedQuoteIds = quoteIds
            });
        }

        return result;
    }

    public static string JsonType(JsonNode? value) =>
        value?.GetValueKind() switch
        {
            JsonValueKind.Object => "an object",
            JsonValueKind.Array => "an array",
            JsonValueKind.String => "a string",
            JsonValueKind.True or JsonValueKind.False => "true/false",
            JsonValueKind.Number => "a number",
            JsonValueKind.Null => "null",
            _ => "undefined"
        };

    private static IReadOnlyList<JsonNode?> GetQuoteIdItems(JsonNode value)
    {
        if (value is JsonValue scalar && scalar.GetValueKind() == JsonValueKind.String)
        {
            var parts = Regex.Split(scalar.GetValue<string>(), @"[\s,;]+");
            return parts
                .Where(part => part.Length > 0)
                .Select(part => (JsonNode?)JsonValue.Create(part))
                .ToArray();
        }

        return value is JsonArray array ? array.ToArray() : [value];
    }

    private static bool TryGetQuoteNumber(JsonNode? item, out BigInteger number)
    {
        number = BigInteger.Zero;
        if (item is not JsonValue value)
        {
            return false;
        }

        if (value.GetValueKind() == JsonValueKind.String)
        {
            var text = value.GetValue<string>().Trim();
            return text.Length > 0
                && text.All(char.IsDigit)
                && BigInteger.TryParse(
                    text,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out number);
        }

        if (value.GetValueKind() != JsonValueKind.Number)
        {
            return false;
        }

        var raw = value.ToJsonString();
        if (raw.IndexOfAny(['.', 'e', 'E']) >= 0)
        {
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                || !double.IsFinite(parsed)
                || Math.Truncate(parsed) != parsed)
            {
                return false;
            }

            number = new BigInteger(parsed);
            return true;
        }

        return BigInteger.TryParse(
            raw,
            NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,
            out number);
    }

    private static JsonArray ToJsonArray(IEnumerable<BigInteger> values) =>
        new(values.Select(value =>
            JsonNode.Parse(value.ToString(CultureInfo.InvariantCulture))).ToArray());

    private static bool IsEmptyString(JsonNode value) =>
        value is JsonValue scalar
        && scalar.GetValueKind() == JsonValueKind.String
        && scalar.GetValue<string>().Length == 0;

    private static string PythonRepr(JsonNode? value)
    {
        if (value is null)
        {
            return "None";
        }

        if (value is JsonObject jsonObject)
        {
            return "{" + string.Join(", ", jsonObject.Select(pair =>
                $"{QuotePython(pair.Key)}: {PythonRepr(pair.Value)}")) + "}";
        }

        if (value is JsonArray jsonArray)
        {
            return "[" + string.Join(", ", jsonArray.Select(PythonRepr)) + "]";
        }

        return value.GetValueKind() switch
        {
            JsonValueKind.String => QuotePython(value.GetValue<string>()),
            JsonValueKind.True => "True",
            JsonValueKind.False => "False",
            _ => value.ToJsonString()
        };
    }

    private static string QuotePython(string value)
    {
        var quote = value.Contains('\'') && !value.Contains('"') ? '"' : '\'';
        var escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(quote.ToString(), $"\\{quote}", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal);
        return $"{quote}{escaped}{quote}";
    }
}
