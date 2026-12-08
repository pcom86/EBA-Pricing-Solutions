#nullable enable

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TenderTool.Infrastructure.Persistence;

internal sealed class LegacyPythonValueReader
{
    private const string DataclassMarker = "__dataclass__";

    private static bool IsSupportedClass(string className) =>
        className switch
        {
        "AccidentalDeathCategory" or
        "AccidentalDisabilityCategory" or
        "AgeBand" or
        "BenefitLayer" or
        "CICategory" or
        "Category" or
        "CategorySet" or
        "DismembermentCategory" or
        "EducationCategory" or
        "ExtFCBenefit" or
        "ExtendedFamilyCategory" or
        "FCCategory" or
        "GIPCategory" or
        "GIPTIPBenefit" or
        "GLACategory" or
        "HCCWaiver" or
        "LSDBCategory" or
        "MemberRow" or
        "OrbAgeBand" or
        "OrbFlexCategory" or
        "OrbProductDetail" or
        "PeriodDef" or
        "PremiumRefund" or
        "Quote" or
        "SCIncomeCategory" or
        "SchemeInputs" or
        "SchemeState" or
        "Selection" or
        "SpouseGLACategory" or
        "SpouseLSDBCategory" or
        "TIPCategory" or
        "TerminalIllnessCategory" => true,
            _ => false
        };

    public JsonNode? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => JsonValue.Create(true),
        JsonValueKind.False => JsonValue.Create(false),
        JsonValueKind.String => JsonValue.Create(value.GetString()),
        JsonValueKind.Number => JsonNode.Parse(value.GetRawText()),
        JsonValueKind.Array => ReadArray(value),
        JsonValueKind.Object => ReadObject(value),
        _ => throw Malformed(value)
    };

    private JsonArray ReadArray(JsonElement value)
    {
        var result = new JsonArray();
        foreach (var item in value.EnumerateArray())
        {
            result.Add(Read(item));
        }

        return result;
    }

    private JsonNode ReadObject(JsonElement value)
    {
        var properties = value.EnumerateObject().ToArray();
        if (properties.Length == 1 && properties[0].Name == "__date__")
        {
            return ReadDate(properties[0].Value);
        }

        if (properties.Length == 1 && properties[0].Name == "__set__")
        {
            return ReadSet(properties[0].Value);
        }

        if (properties.Length == 1 && properties[0].Name == "__dict__")
        {
            return ReadDictionary(properties[0].Value);
        }

        if (properties.Length == 2 && properties.Any(property => property.Name == DataclassMarker))
        {
            return ReadDataclass(value, properties);
        }

        throw Malformed(value);
    }

    private static JsonValue ReadDate(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String
            || !DateOnly.TryParseExact(
                value.GetString(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
        {
            throw Malformed(value);
        }

        return JsonValue.Create(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))!;
    }

    private JsonArray ReadSet(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw Malformed(value);
        }

        return ReadArray(value);
    }

    private JsonObject ReadDictionary(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw Malformed(value);
        }

        var result = new JsonObject();
        foreach (var pair in value.EnumerateArray())
        {
            if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2)
            {
                throw Malformed(pair);
            }

            var key = Read(pair[0]);
            var name = KeyText(key);
            if (result.ContainsKey(name))
            {
                throw Malformed(pair);
            }

            result[name] = Read(pair[1]);
        }

        return result;
    }

    private JsonObject ReadDataclass(JsonElement value, JsonProperty[] properties)
    {
        var nameElement = properties.Single(property => property.Name == DataclassMarker).Value;
        var fieldsElement = properties.Single(property => property.Name == "fields").Value;
        if (nameElement.ValueKind != JsonValueKind.String || fieldsElement.ValueKind != JsonValueKind.Object)
        {
            throw Malformed(value);
        }

        var className = nameElement.GetString()!;
        if (!IsSupportedClass(className))
        {
            throw new InvalidDataException(
                $"state_persistence: unknown class '{className}' in saved file - "
                + "this file may be from a newer/different app version. Cannot reconstruct.");
        }

        var fields = new JsonObject();
        foreach (var field in fieldsElement.EnumerateObject())
        {
            fields[field.Name] = Read(field.Value);
        }

        return new JsonObject
        {
            ["__legacy_class"] = nameElement.GetString(),
            ["fields"] = fields
        };
    }

    private static string KeyText(JsonNode? value) => value switch
    {
        JsonValue json when json.TryGetValue<string>(out var text) => text,
        JsonValue json when json.TryGetValue<long>(out var integer) =>
            integer.ToString(CultureInfo.InvariantCulture),
        JsonValue json when json.TryGetValue<int>(out var integer) =>
            integer.ToString(CultureInfo.InvariantCulture),
        _ => throw MalformedNode(value)
    };

    private static InvalidDataException Malformed(JsonElement value) =>
        new($"state_persistence: malformed dict in saved file: {value.GetRawText()}");

    private static InvalidDataException MalformedNode(JsonNode? value) =>
        new($"state_persistence: malformed dict in saved file: {value?.ToJsonString() ?? "null"}");
}
