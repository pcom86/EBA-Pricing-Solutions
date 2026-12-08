#nullable enable

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Globalization;
using TenderTool.Domain.Products;

namespace TenderTool.Infrastructure.Persistence;

internal sealed class LegacyPythonBenefitMapper
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) }
    };

    public StateDocument.BenefitEntryDocument Map(
        JsonObject value,
        string productCode,
        int categoryId,
        bool isDetail)
    {
        var (className, fields) = ReadDataclass(value);
        var kind = className switch
        {
            "GIPTIPBenefit" => "gip_tip",
            "ExtFCBenefit" => "extended_family",
            "OrbProductDetail" => "orb",
            _ => throw UnknownClass(className)
        };
        ValidateFields(className, fields);
        var mappedValue = new JsonObject { ["kind"] = kind };
        foreach (var (key, fieldValue) in fields)
        {
            if (className == "OrbProductDetail" && key == "age_bands")
            {
                if (fieldValue is not null)
                {
                    mappedValue["orb_age_bands"] = ExpandValue(fieldValue);
                }

                continue;
            }

            mappedValue[key] = ExpandValue(fieldValue);
        }

        var entry = new JsonObject
        {
            ["product_code"] = productCode,
            ["category_id"] = categoryId,
            ["is_detail"] = isDetail,
            ["value"] = mappedValue
        };
        return entry.Deserialize<StateDocument.BenefitEntryDocument>(JsonOptions)
            ?? throw new InvalidDataException("state_persistence: malformed legacy benefit.");
    }

    public JsonArray MapProductCategories(JsonObject? products)
    {
        var result = new JsonArray();
        foreach (var (productCode, categories) in products ?? new JsonObject())
        {
            foreach (var (categoryKey, value) in RequireObject(categories))
            {
                var (className, fields) = ReadDataclass(value as JsonObject
                    ?? throw new InvalidDataException("state_persistence: malformed legacy category."));
                if (!string.Equals(ProductCode(className), productCode, StringComparison.Ordinal))
                {
                    throw UnknownClass(className);
                }

                result.Add(MapProductCategory(productCode, categoryKey, fields));
            }
        }

        return result;
    }

    internal static void ValidateProductFields(
        string className, string productCode, int? categoryId, JsonElement fields)
    {
        var product = ProductCategory(className);
        if (product is null || product.Value.Code != productCode)
        {
            return;
        }

        foreach (var field in fields.EnumerateObject())
        {
            if (field.Name != "variant" && !(className == "GLACategory" && field.Name == "include_waiver")
                && !product.Value.Category.HasField(field.Name))
            {
                throw new InvalidDataException(
                    $"state_persistence: unsupported Python product field '{productCode}' "
                    + $"category {categoryId?.ToString(CultureInfo.InvariantCulture) ?? "?"}.{field.Name}.");
            }
        }
    }

    internal static void ValidateRawBenefit(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                ValidateRawBenefit(item);
            }
        }
        else if (value.ValueKind == JsonValueKind.Object
            && value.TryGetProperty("__dataclass__", out var name)
            && name.ValueKind == JsonValueKind.String
            && value.TryGetProperty("fields", out var fields) && fields.ValueKind == JsonValueKind.Object
            && FieldsFor(name.GetString()!) is { } allowed)
        {
            LegacyPythonStateAdapter.ValidateRawFields(fields, name.GetString()!, allowed);
            foreach (var field in fields.EnumerateObject())
            {
                ValidateRawBenefit(field.Value);
            }
        }
    }

    private static JsonNode? ExpandValue(JsonNode? value)
    {
        if (value is JsonArray array)
        {
            return new JsonArray(array.Select(ExpandValue).ToArray());
        }

        if (value is not JsonObject obj)
        {
            return value?.DeepClone();
        }

        if (!obj.TryGetPropertyValue("__legacy_class", out var classNode))
        {
            return obj.DeepClone();
        }

        var className = classNode?.GetValue<string>() ?? string.Empty;
        var fields = obj["fields"]?.AsObject()
            ?? throw new InvalidDataException("state_persistence: malformed legacy dataclass.");
        ValidateFields(className, fields);
        var expanded = new JsonObject();
        foreach (var (key, fieldValue) in fields)
        {
            expanded[key] = ExpandValue(fieldValue);
        }

        return expanded;
    }

    private static (string Name, JsonObject Fields) ReadDataclass(JsonObject value)
    {
        var name = value["__legacy_class"]?.GetValue<string>()
            ?? throw new InvalidDataException("state_persistence: malformed legacy dataclass.");
        var fields = value["fields"]?.AsObject()
            ?? throw new InvalidDataException("state_persistence: malformed legacy dataclass.");
        return (name, fields);
    }

    private static void ValidateFields(string className, JsonObject fields)
    {
        var allowed = FieldsFor(className) ?? throw UnknownClass(className);
        foreach (var key in fields.Select(pair => pair.Key))
        {
            if (!allowed.Contains(key, StringComparer.Ordinal))
            {
                throw new InvalidDataException(
                    $"state_persistence: unsupported field '{key}' in legacy class '{className}'.");
            }
        }
    }

    private static string[]? FieldsFor(string className) => className switch
    {
        "GIPTIPBenefit" =>
        [ // standards-allow: HARDCODED_LIST -- historical Python persistence field keys required for V2/V3 compatibility, not operational master data
            "category_name", "initial", "extended", "waiver_pct_specified",
            "employer_waiver", "employee_waiver", "hcc"
        ],
        "PeriodDef" =>
        [ // standards-allow: HARDCODED_LIST -- historical Python persistence field keys required for V2/V3 compatibility, not operational master data
            "disability_type", "initial_period", "waiver_included", "layers",
            "plus_additional_pct", "plus_additional_threshold", "overall_maximum"
        ],
        "BenefitLayer" => ["pct", "threshold"],
        "HCCWaiver" =>
        [ // standards-allow: HARDCODED_LIST -- historical Python persistence field keys required for V2/V3 compatibility, not operational master data
            "include", "payment_period_months", "payment_type", "nominal_amount",
            "escalation_type", "escalation_pct"
        ],
        "ExtFCBenefit" =>
        [ // standards-allow: HARDCODED_LIST -- historical Python persistence field keys required for V2/V3 compatibility, not operational master data
            "category_name", "ext_other_fam_selected", "ext_parents_selected",
            "proportion_males", "average_annual_salary", "extended_parent_dist_available",
            "extended_family_dist_available", "parent_bands", "family_bands"
        ],
        "AgeBand" => ["start_age", "end_age", "cover"], // standards-allow: HARDCODED_LIST -- historical Python persistence field keys required for V2/V3 compatibility, not operational master data
        "OrbProductDetail" => OrbFields,
        "OrbAgeBand" => ["start_age"],
        "OrbFlexCategory" => ["label", "multiple"],
        _ => null
    };

    private static JsonObject MapProductCategory(string productCode, string categoryKey, JsonObject fields)
    {
        var mappedFields = new JsonArray();
        foreach (var (name, value) in fields)
        {
            if (name != "variant" && !(productCode == "GLA" && name == "include_waiver"))
            {
                mappedFields.Add(MapProductField(name, value));
            }
        }

        return new JsonObject
        {
            ["product_code"] = productCode,
            ["category_id"] = ParseCategoryId(categoryKey),
            ["variant"] = Copy(fields, "variant"),
            ["fields"] = mappedFields
        };
    }

    private static JsonObject MapProductField(string name, JsonNode? value)
    {
        var field = new JsonObject { ["key"] = name };
        if (value is null)
        {
            return field;
        }

        if (value is JsonValue json && json.TryGetValue<bool>(out var boolean))
        {
            field["kind"] = "boolean";
            field["boolean_value"] = boolean;
        }
        else if (TryInteger(value, out var integer))
        {
            field["kind"] = "integer";
            field["integer_value"] = integer;
        }
        else if (TryDecimal(value, out var number))
        {
            field["kind"] = "number";
            field["number_value"] = number;
        }
        else if (value is JsonValue textValue && textValue.TryGetValue<string>(out var text))
        {
            field["kind"] = "text";
            field["text_value"] = text;
        }
        else
        {
            throw new InvalidDataException(
                $"state_persistence: unsupported value for legacy product field '{name}'.");
        }

        return field;
    }

    private static string ProductCode(string className) =>
        ProductCategory(className)?.Code ?? throw UnknownClass(className);

    // These instances identify supported fields; imported defaults still come from the registry.
    private static (string Code, IProductCategoryData Category)? ProductCategory(string className) => className switch
    {
        "GLACategory" => ("GLA", new GlaCategory()),
        "LSDBCategory" => ("LSDB", new LsdbCategory("", "", "", "")),
        "CICategory" => ("CI", new CiCategory("", "", "")),
        "SpouseGLACategory" => ("Spouse - GLA", new SpouseGlaCategory("")),
        "SpouseLSDBCategory" => ("Spouse - LSDB", new SpouseLsdbCategory("")),
        "FCCategory" => ("FC", new FcCategory()),
        "GIPCategory" => ("GIP", new GipCategory()),
        "TIPCategory" => ("TIP", new TipCategory()),
        "ExtendedFamilyCategory" => ("Extended Family Cover", new ExtendedFamilyCategory()),
        "SCIncomeCategory" => ("Spouses & Children's Income Cover", new ScIncomeCategory("")),
        "EducationCategory" => ("Education", new EducationCategory()),
        "TerminalIllnessCategory" => ("Terminal Illness Cover", new TerminalIllnessCategory()),
        "AccidentalDeathCategory" => ("Accidental Death", new AccidentalDeathCategory()),
        "AccidentalDisabilityCategory" => ("Accidental Disability", new AccidentalDisabilityCategory()),
        "DismembermentCategory" => ("Dismemberment", new DismembermentCategory()),
        _ => null
    };

    internal static int ParseCategoryId(string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
            ? id
            : throw new InvalidDataException($"state_persistence: malformed category id '{value}'.");

    internal static JsonObject RequireObject(JsonNode? value) =>
        value as JsonObject
        ?? throw new InvalidDataException("state_persistence: malformed legacy dictionary.");

    private static JsonNode? Copy(JsonObject fields, string key) =>
        fields.TryGetPropertyValue(key, out var node) ? node?.DeepClone() : null;

    private static bool TryInteger(JsonNode value, out long result)
    {
        if (value is JsonValue json && json.TryGetValue(out result))
        {
            return true;
        }

        result = 0;
        return false;
    }

    private static bool TryDecimal(JsonNode value, out decimal result)
    {
        if (value is JsonValue json && json.TryGetValue(out result))
        {
            return true;
        }

        result = 0;
        return false;
    }

    private static readonly string[] OrbFields =
    [ // standards-allow: HARDCODED_LIST -- historical Python persistence field keys required for V2/V3 compatibility, not operational master data
        "benefit_structure", "rand_or_multiple", "max_total_flex_cover", "max_on_joining",
        "max_at_anniversary", "max_life_event", "age_definition", "specified_date_day",
        "specified_date_month", "increments_offered", "core_cover_applicable_1",
        "separate_core_orb_combination_1", "age_bands", "flexible_increments_allowed",
        "max_level_change", "total_insured_eoh_display_based_on", "max_voluntary_flex",
        "core_cover_applicable_2", "separate_core_orb_combination_2", "flex_categories"
    ];

    private static InvalidDataException UnknownClass(string className) =>
        new($"state_persistence: unknown class '{className}' in saved file - this file may be from a newer/different app version. Cannot reconstruct.");
}
