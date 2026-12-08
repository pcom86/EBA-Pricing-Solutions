#nullable enable

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using TenderTool.Domain.Rules;

namespace TenderTool.Infrastructure.Persistence;

internal sealed class LegacyPythonQuoteMapper
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) }
    };
    private readonly LegacyPythonBenefitMapper _benefits = new();

    private static readonly string[] QuoteFields =
    [ // standards-allow: HARDCODED_LIST -- Python Quote persistence field names, not operational master data
        "name", "scheme", "scheme_codes", "pref_variant", "selection", "allocation",
        "benefits", "benefit_details", "locked", "members", "member_lineage", "premium_refund"
    ];
    private static readonly string[] SchemeFields =
    [ // standards-allow: HARDCODED_LIST -- Python SchemeInputs persistence field names, not operational master data
        "quote_type", "quote_group", "quote_number", "doer", "checker", "scheme_name",
        "effective_date_of_data", "calc_date", "commencement", "intermediary", "broker",
        "client_manager", "branch", "alexander_forbes_scheme", "commission_scale_country",
        "pct_commission_applied", "initial_commission", "collection_commission",
        "collection_fee_pct_api", "include_vat_on_commission", "namibian_stamp_duty",
        "premium_frequency", "fee_structure", "gla_annual_rand_fee", "gla_admin_fee_pct_api",
        "industry", "secondary_industry", "country", "salary_definition", "pear_tgp_pct"
    ];
    private static readonly string[] RefundFields =
    [ // standards-allow: HARDCODED_LIST -- Python PremiumRefund persistence field names, not operational master data
        "enabled", "period", "premium_definition", "share_pct", "pct_of_premium",
        "losses_carried_forward", "pro_loading", "applies"
    ];

    internal static void ValidateRawQuote(JsonElement quote)
    {
        if (!TryFields(quote, "Quote", out var fields))
        {
            return;
        }

        LegacyPythonStateAdapter.ValidateRawFields(fields, "Quote", QuoteFields);
        ValidateRawChild(fields, "scheme", "SchemeInputs", SchemeFields);
        ValidateRawChild(fields, "premium_refund", "PremiumRefund", RefundFields);
        if (fields.TryGetProperty("benefit_details", out var details))
        {
            ValidateRawBenefitEntries(details);
        }
    }

    private static void ValidateRawChild(JsonElement parent, string key, string className, string[] allowed)
    {
        if (parent.TryGetProperty(key, out var child) && TryFields(child, className, out var fields))
        {
            LegacyPythonStateAdapter.ValidateRawFields(fields, className, allowed);
        }
    }

    private static bool TryFields(JsonElement value, string expected, out JsonElement fields)
    {
        fields = default;
        return value.ValueKind == JsonValueKind.Object
            && value.TryGetProperty("__dataclass__", out var name)
            && name.ValueKind == JsonValueKind.String && name.GetString() == expected
            && value.TryGetProperty("fields", out fields) && fields.ValueKind == JsonValueKind.Object;
    }

    private static void ValidateRawBenefitEntries(JsonElement details)
    {
        if (details.ValueKind != JsonValueKind.Object || !details.TryGetProperty("__dict__", out var products)
            || products.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var product in products.EnumerateArray())
        {
            if (product.ValueKind != JsonValueKind.Array || product.GetArrayLength() != 2
                || product[1].ValueKind != JsonValueKind.Object
                || !product[1].TryGetProperty("__dict__", out var categories)
                || categories.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var category in categories.EnumerateArray())
            {
                if (category.ValueKind == JsonValueKind.Array && category.GetArrayLength() == 2)
                {
                    LegacyPythonBenefitMapper.ValidateRawBenefit(category[1]);
                }
            }
        }
    }

    public StateDocument.QuoteDocument Map(JsonObject value)
    {
        var fields = Fields(value, "Quote");
        var document = new JsonObject
        {
            ["name"] = Clone(fields, "name"),
            ["scheme"] = MapScheme(Fields(fields["scheme"]!.AsObject(), "SchemeInputs")),
            ["allocations"] = MapAssignments(fields["allocation"] as JsonObject),
            ["locks"] = MapAssignments(fields["locked"] as JsonObject),
            ["scheme_codes"] = Clone(fields, "scheme_codes") ?? new JsonObject(),
            ["preferred_variants"] = Clone(fields, "pref_variant") ?? new JsonObject(),
            ["selection"] = MapSelection(fields["selection"] as JsonObject),
            ["product_categories"] = _benefits.MapProductCategories(fields["benefits"] as JsonObject),
            ["premium_refund"] = MapPremiumRefund(fields["premium_refund"] as JsonObject),
            ["benefits"] = MapBenefitDetails(fields["benefit_details"] as JsonObject),
            ["members"] = MapMembers(fields["members"] as JsonObject, fields["member_lineage"] as JsonObject)
        };
        return document.Deserialize<StateDocument.QuoteDocument>(JsonOptions)
            ?? throw new InvalidDataException("state_persistence: malformed legacy Quote.");
    }

    private JsonObject MapScheme(JsonObject fields)
    {
        var details = new JsonObject
        {
            ["quote_type"] = Clone(fields, "quote_type"),
            ["quote_group"] = Clone(fields, "quote_group"),
            ["quote_number"] = Clone(fields, "quote_number"),
            ["doer"] = Clone(fields, "doer"),
            ["checker"] = Clone(fields, "checker"),
            ["scheme_name"] = Clone(fields, "scheme_name"),
            ["effective_date_of_data"] = Clone(fields, "effective_date_of_data"),
            ["calculation_date"] = Clone(fields, "calc_date"),
            ["commencement_date"] = Clone(fields, "commencement"),
            ["intermediary"] = Clone(fields, "intermediary"),
            ["broker"] = Clone(fields, "broker"),
            ["client_manager"] = Clone(fields, "client_manager"),
            ["branch"] = Clone(fields, "branch"),
            ["is_alexander_forbes_scheme"] = Clone(fields, "alexander_forbes_scheme")
        };
        return new JsonObject
        {
            ["details"] = details,
            ["commission"] = MapCommission(fields),
            ["fees"] = MapFees(fields),
            ["rating"] = MapRating(fields)
        };
    }

    private static JsonObject MapCommission(JsonObject fields) => new()
    {
        ["scale_country"] = Clone(fields, "commission_scale_country"),
        ["percentage_applied"] = Clone(fields, "pct_commission_applied"),
        ["initial_commission"] = Clone(fields, "initial_commission"),
        ["collection_commission"] = Clone(fields, "collection_commission"),
        ["collection_fee_percentage_of_api"] = Clone(fields, "collection_fee_pct_api"),
        ["include_vat"] = Clone(fields, "include_vat_on_commission"),
        ["namibian_stamp_duty"] = Clone(fields, "namibian_stamp_duty")
    };

    private static JsonObject MapFees(JsonObject fields) => new()
    {
        ["premium_frequency"] = Clone(fields, "premium_frequency"),
        ["structure"] = Clone(fields, "fee_structure"),
        ["gla_annual_rand_fee"] = Clone(fields, "gla_annual_rand_fee"),
        ["gla_admin_fee_percentage_of_api"] = Clone(fields, "gla_admin_fee_pct_api")
    };

    private static JsonObject MapRating(JsonObject fields) => new()
    {
        ["primary_industry"] = Clone(fields, "industry"),
        ["secondary_industry"] = Clone(fields, "secondary_industry"),
        ["rating_region"] = Clone(fields, "country"),
        ["salary_definition"] = Clone(fields, "salary_definition"),
        ["pear_tgp_percentage"] = Clone(fields, "pear_tgp_pct")
    };

    private static JsonArray MapAssignments(JsonObject? values)
    {
        var result = new JsonArray();
        foreach (var (product, categories) in values ?? new JsonObject())
        {
            if (categories is not JsonArray categoryIds)
            {
                throw new InvalidDataException("state_persistence: malformed legacy category assignment.");
            }

            result.Add(new JsonObject
            {
                ["product_code"] = product,
                ["category_ids"] = new JsonArray(categoryIds.Select(CloneValue).ToArray())
            });
        }

        return result;
    }

    private static JsonObject? MapSelection(JsonObject? selection)
    {
        if (selection is null)
        {
            return null;
        }

        return Clone(Fields(selection, "Selection"), "state")?.AsObject() ?? new JsonObject();
    }

    private static JsonObject MapPremiumRefund(JsonObject? refund)
    {
        var fields = refund is null ? new JsonObject() : Fields(refund, "PremiumRefund");
        return new JsonObject
        {
            ["enabled"] = Clone(fields, "enabled"),
            ["period"] = Clone(fields, "period"),
            ["premium_definition"] = Clone(fields, "premium_definition"),
            ["share_pct"] = Clone(fields, "share_pct"),
            ["pct_of_premium"] = Clone(fields, "pct_of_premium"),
            ["losses_carried_forward"] = Clone(fields, "losses_carried_forward"),
            ["pro_loading"] = Clone(fields, "pro_loading"),
            ["applies"] = Clone(fields, "applies") ?? new JsonObject()
        };
    }

    private JsonArray MapBenefitDetails(JsonObject? values)
    {
        var result = new JsonArray();
        foreach (var (product, categories) in values ?? new JsonObject())
        {
            foreach (var (categoryKey, value) in LegacyPythonBenefitMapper.RequireObject(categories))
            {
                var categoryId = LegacyPythonBenefitMapper.ParseCategoryId(categoryKey);
                var data = value as JsonObject
                    ?? throw new InvalidDataException("state_persistence: malformed legacy benefit.");
                result.Add(JsonSerializer.SerializeToNode(
                    _benefits.Map(data, product, categoryId, isDetail: true), JsonOptions));
            }
        }

        return result;
    }

    private static JsonObject MapMembers(JsonObject? members, JsonObject? lineage)
    {
        var sheets = new JsonArray();
        foreach (var (name, rows) in members ?? new JsonObject())
        {
            var rowValues = rows as JsonArray
                ?? throw new InvalidDataException("state_persistence: malformed legacy member sheet.");
            sheets.Add(new JsonObject
            {
                ["name"] = name,
                ["rows"] = new JsonArray(rowValues.Select(MapMemberRow).ToArray())
            });
        }

        return new JsonObject
        {
            ["sheets"] = sheets,
            ["lineage"] = MapLineage(lineage)
        };
    }

    private static JsonObject? MapLineage(JsonObject? lineage)
    {
        if (lineage is null || lineage.Count == 0)
        {
            return null;
        }

        return new JsonObject
        {
            ["schema_version"] = Clone(lineage, "schema_version"),
            ["source_dataset_id"] = Clone(lineage, "source_dataset_id"),
            ["quote_dataset_id"] = Clone(lineage, "quote_dataset_id"),
            ["derived_from_dataset_id"] = Clone(lineage, "derived_from_dataset_id"),
            ["lineage_status"] = Clone(lineage, "lineage_status"),
            ["created_at"] = Clone(lineage, "created_at"),
            ["initial_snapshot"] = Clone(lineage, "initial_snapshot"),
            ["changes"] = Clone(lineage, "changes") ?? new JsonArray(),
            ["final_snapshot"] = Clone(lineage, "final_snapshot")
        };
    }

    private static JsonObject MapMemberRow(JsonNode? value)
    {
        var fields = Fields(value?.AsObject() ?? new JsonObject(), "MemberRow").DeepClone().AsObject();
        fields.Remove("computed");
        return fields;
    }

    private static (string Name, JsonObject Fields) ReadDataclass(JsonNode? value)
    {
        var obj = value as JsonObject
            ?? throw new InvalidDataException("state_persistence: malformed legacy dataclass.");
        var name = obj["__legacy_class"]?.GetValue<string>()
            ?? throw new InvalidDataException("state_persistence: malformed legacy dataclass.");
        return (name, obj["fields"]?.AsObject()
            ?? throw new InvalidDataException("state_persistence: malformed legacy dataclass."));
    }

    private static JsonObject Fields(JsonObject value, string expectedClass)
    {
        var (actual, fields) = ReadDataclass(value);
        if (!string.Equals(actual, expectedClass, StringComparison.Ordinal))
        {
            throw UnknownClass(actual);
        }

        return fields;
    }

    private static JsonNode? Clone(JsonObject value, string key) =>
        value.TryGetPropertyValue(key, out var node) ? CloneValue(node) : null;

    private static JsonNode? CloneValue(JsonNode? value) => value?.DeepClone();

    private static InvalidDataException UnknownClass(string className) =>
        new($"state_persistence: unknown class '{className}' in saved file - this file may be from a newer/different app version. Cannot reconstruct.");
}
