#nullable enable

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using TenderTool.Domain.Products;

namespace TenderTool.Application.Import;

public static class TenderCoercion
{
    public static bool IsTruthy(JsonNode? value)
    {
        if (value is null)
        {
            return false;
        }

        return value.GetValueKind() switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False or JsonValueKind.Null => false,
            JsonValueKind.String => value.GetValue<string>().Length > 0,
            JsonValueKind.Number => IsNonZeroNumber(value),
            JsonValueKind.Array => ((JsonArray)value).Count > 0,
            JsonValueKind.Object => ((JsonObject)value).Count > 0,
            _ => false
        };
    }

    public static bool AsBool(JsonNode? value)
    {
        if (value is null)
        {
            return false;
        }

        if (value.GetValueKind() == JsonValueKind.True)
        {
            return true;
        }

        if (value.GetValueKind() == JsonValueKind.False)
        {
            return false;
        }

        if (value.GetValueKind() == JsonValueKind.Number)
        {
            return IsNonZeroNumber(value);
        }

        return PythonString(value).Trim().ToLowerInvariant() is "yes" or "true" or "y" or "1";
    }

    public static string FirstTruthyText(params JsonNode?[] values)
    {
        foreach (var value in values)
        {
            if (IsTruthy(value))
            {
                return PythonString(value);
            }
        }

        return string.Empty;
    }

    public static string PythonString(JsonNode? value)
    {
        if (value is null)
        {
            return "None";
        }

        return value.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.True => "True",
            JsonValueKind.False => "False",
            JsonValueKind.Number => PythonNumberString(value),
            JsonValueKind.Array => PythonArrayString((JsonArray)value),
            JsonValueKind.Object => PythonObjectString((JsonObject)value),
            _ => string.Empty
        };
    }

    public static IReadOnlyDictionary<string, ProductFieldValue?> ProductFieldValues(
        TenderTile tile)
    {
        var fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal);
        foreach (var (key, value) in tile.Fields)
        {
            fields[key] = ToProductFieldValue(value);
        }

        fields["category_name"] = ProductFieldValue.FromText(
            tile.Values.ContainsKey("category_name")
                ? PythonString(tile.CategoryName)
                : string.Empty);

        CopyTopLevelField(fields, tile, "lsdb_type");
        CopyTopLevelField(fields, tile, "ci_type");
        CopyTopLevelField(fields, tile, "variant");
        CopyTopLevelField(fields, tile, "product");

        return fields;
    }

    private static void CopyTopLevelField(
        IDictionary<string, ProductFieldValue?> fields,
        TenderTile tile,
        string key)
    {
        if (tile.Values.TryGetPropertyValue(key, out var value))
        {
            fields[key] = ToProductFieldValue(value);
        }
    }

    public static string? VariantFrom(TenderTile tile)
    {
        var fields = ProductFieldValues(tile);
        ProductFieldValue? Get(string key) =>
            fields.TryGetValue(key, out var value) ? value : null;

        var result = ProductRules.VariantFrom(
            new ProductVariantTile
            {
                LsdbType = Get("lsdb_type"),
                CiType = Get("ci_type"),
                Variant = Get("variant"),
                Fields = fields,
                Product = Get("product")
            },
            string.Empty);
        return result.Length == 0 ? null : result;
    }

    private static ProductFieldValue? ToProductFieldValue(JsonNode? value)
    {
        if (value is null)
        {
            return null;
        }

        return value.GetValueKind() switch
        {
            JsonValueKind.True => ProductFieldValue.FromBoolean(true),
            JsonValueKind.False => ProductFieldValue.FromBoolean(false),
            JsonValueKind.String => ProductFieldValue.FromText(value.GetValue<string>()),
            JsonValueKind.Number => ToNumericFieldValue(value),
            _ => ProductFieldValue.FromText(PythonString(value))
        };
    }

    private static ProductFieldValue ToNumericFieldValue(JsonNode value)
    {
        var raw = value.ToJsonString();
        if (raw.IndexOfAny(['.', 'e', 'E']) < 0
            && long.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer))
        {
            return ProductFieldValue.FromInteger(integer);
        }

        return decimal.TryParse(
            raw,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var number)
                ? ProductFieldValue.FromNumber(number)
                : ProductFieldValue.FromText(raw);
    }

    private static bool IsNonZeroNumber(JsonNode value) =>
        double.TryParse(
            value.ToJsonString(),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var number)
        && number != 0d;

    private static string PythonNumberString(JsonNode value)
    {
        var raw = value.ToJsonString();
        if (raw.IndexOfAny(['.', 'e', 'E']) < 0)
        {
            return raw;
        }

        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return raw;
        }

        var text = number.ToString("R", CultureInfo.InvariantCulture);
        if (!text.Contains('.') && !text.Contains('E') && !text.Contains('e'))
        {
            text += ".0";
        }

        return text.Replace("E", "e", StringComparison.Ordinal);
    }

    private static string PythonArrayString(JsonArray values) =>
        "[" + string.Join(", ", values.Select(PythonRepr)) + "]";

    private static string PythonObjectString(JsonObject values) =>
        "{" + string.Join(", ", values.Select(pair =>
            $"{PythonRepr(JsonValue.Create(pair.Key))}: {PythonRepr(pair.Value)}")) + "}";

    private static string PythonRepr(JsonNode? value)
    {
        if (value is null)
        {
            return "None";
        }

        return value.GetValueKind() switch
        {
            JsonValueKind.String => Quote(PythonString(value)),
            JsonValueKind.Array => PythonArrayString((JsonArray)value),
            JsonValueKind.Object => PythonObjectString((JsonObject)value),
            _ => PythonString(value)
        };
    }

    private static string Quote(string value)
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
