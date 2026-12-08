#nullable enable

using System.Text.Json;
using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;

namespace TenderTool.Infrastructure.Persistence;

internal static class LegacyPythonStateAdapter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };
    private static readonly string[] StateFields = // standards-allow: HARDCODED_LIST -- Python SchemeState persistence field names, not operational master data
        ["categories", "quotes", "active", "summary"];

    public static AppState ReadState(JsonElement payload, StatePersistenceMapper mapper)
    {
        ValidateLegacyFieldsBeforeDecoding(payload);
        var parsed = new LegacyPythonValueReader().Read(payload) as JsonObject
            ?? throw new InvalidDataException("state_persistence: malformed saved state.");
        var fields = ReadClass(parsed, "SchemeState");
        ValidateFields(fields, StateFields);
        var categories = ReadCategories(fields["categories"]);
        var quotes = new JsonArray();
        foreach (var quote in RequireArray(fields["quotes"]))
        {
            quotes.Add(new LegacyPythonQuoteMapper().Map(quote?.AsObject()
                ?? throw new InvalidDataException("state_persistence: malformed legacy Quote.")));
        }

        var document = new JsonObject
        {
            ["active_index"] = Copy(fields, "active"),
            ["summary"] = Copy(fields, "summary") ?? new JsonObject(),
            ["categories"] = categories,
            ["quotes"] = quotes
        }.Deserialize<StateDocument.AppStateDocument>(JsonOptions)
            ?? throw new InvalidDataException("state_persistence: malformed saved state.");
        return mapper.ToState(document);
    }

    private static void ValidateLegacyFieldsBeforeDecoding(JsonElement payload)
    {
        if (!TryProperty(payload, "fields", out var stateFields) || stateFields.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (TryProperty(payload, "__dataclass__", out var name)
            && name.ValueKind == JsonValueKind.String && name.GetString() == "SchemeState")
        {
            ValidateRawFields(stateFields, "SchemeState", StateFields);
        }

        if (!TryProperty(stateFields, "quotes", out var quotes) || quotes.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var quote in quotes.EnumerateArray())
        {
            LegacyPythonQuoteMapper.ValidateRawQuote(quote);
            if (TryProperty(quote, "fields", out var quoteFields)
                && TryProperty(quoteFields, "benefits", out var products)
                && TryProperty(products, "__dict__", out var entries)
                && entries.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in entries.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.Array && entry.GetArrayLength() == 2
                        && entry[0].ValueKind == JsonValueKind.String
                        && TryProperty(entry[1], "__dict__", out var categories)
                        && categories.ValueKind == JsonValueKind.Array)
                    {
                        ValidateCategoryEntries(entry[0].GetString()!, categories);
                    }
                }
            }
        }
    }

    private static void ValidateCategoryEntries(string productCode, JsonElement categories)
    {
        foreach (var entry in categories.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Array || entry.GetArrayLength() != 2
                || !TryProperty(entry[1], "__dataclass__", out var name)
                || name.ValueKind != JsonValueKind.String
                || !TryProperty(entry[1], "fields", out var fields)
                || fields.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var categoryId = int.TryParse(entry[0].ToString(), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var id) ? (int?)id : null;
            LegacyPythonBenefitMapper.ValidateProductFields(name.GetString()!, productCode, categoryId, fields);
        }
    }

    private static bool TryProperty(JsonElement value, string name, out JsonElement property)
    {
        property = default;
        return value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out property);
    }

    internal static void ValidateRawFields(JsonElement fields, string className, IReadOnlyCollection<string> allowed)
    {
        foreach (var field in fields.EnumerateObject())
        {
            if (!allowed.Contains(field.Name, StringComparer.Ordinal))
            {
                throw new InvalidDataException(
                    $"state_persistence: unsupported field '{field.Name}' in legacy class '{className}'.");
            }
        }
    }

    public static void EstablishLegacyBaseline(AppState state)
    {
        foreach (var quote in state.Quotes)
        {
            var lineage = ToLegacyBaseline(quote.Members.Lineage ?? MemberLineage.NewQuoteLineage());
            quote.Members.Lineage = lineage;
            foreach (var sheet in quote.Members.MemberSheetNames)
            {
                EstablishRowIdentities(quote.Members.GetSheetRows(sheet));
            }

            var master = quote.Members.GetSheetRows(MemberData.MasterSheet);
            if (lineage.InitialSnapshot is null && master.Any(row => !row.IsBlank()))
            {
                var rows = master.Select(ToLineageRow).ToArray();
                MemberLineage.CaptureInitialSnapshot(lineage, rows, null, "legacy_v2_save");
            }
        }
    }

    private static QuoteLineage ToLegacyBaseline(QuoteLineage source)
    {
        var ensured = MemberLineage.EnsureQuoteLineage(source);
        var baseline = new QuoteLineage
        {
            SchemaVersion = ensured.SchemaVersion,
            SourceDatasetId = ensured.SourceDatasetId,
            QuoteDatasetId = ensured.QuoteDatasetId,
            DerivedFromDatasetId = ensured.DerivedFromDatasetId,
            LineageStatus = "legacy_baseline",
            CreatedAt = ensured.CreatedAt,
            InitialSnapshot = ensured.InitialSnapshot?.DeepClone(),
            FinalSnapshot = ensured.FinalSnapshot?.DeepClone()
        };
        baseline.Changes.AddRange(ensured.Changes.Select(change => (JsonObject)change.DeepClone()));
        return baseline;
    }

    private static JsonArray ReadCategories(JsonNode? value)
    {
        var fields = ReadClass(value, "CategorySet");
        ValidateFields(fields, "items");
        var result = new JsonArray();
        foreach (var item in RequireArray(fields["items"]))
        {
            var category = ReadClass(item, "Category");
            ValidateFields(category, "code", "name");
            result.Add(new JsonObject
            {
                ["id"] = Copy(category, "code"),
                ["name"] = Copy(category, "name")
            });
        }

        return result;
    }

    private static void EstablishRowIdentities(IReadOnlyList<MemberRow> rows)
    {
        var lineageRows = rows.Select(ToLineageRow).ToArray();
        MemberLineage.EnsureMemberIdentities(
            lineageRows, MemberLineage.RowOriginLegacyBaseline);
        for (var index = 0; index < rows.Count; index++)
        {
            rows[index].MemberRowId = lineageRows[index].MemberRowId ?? string.Empty;
            rows[index].RowOrigin = lineageRows[index].RowOrigin ?? string.Empty;
            rows[index].SourceRowNumber = lineageRows[index].SourceRowNumber is long number
                ? checked((int)number)
                : null;
        }
    }

    private static MemberLineageRow ToLineageRow(MemberRow row) => new()
    {
        Name = row.Name, MemberId = row.MemberId, Gender = row.Gender, Dob = row.Dob,
        Salary = row.Salary, Status = row.Status, DateOfDisability = row.DateOfDisability,
        GlaCat = row.GlaCat, FcCat = row.FcCat, GipCat = row.GipCat, TipCat = row.TipCat,
        MaritalStatus = row.MaritalStatus, DobFlag = row.DobFlag, SalFlag = row.SalFlag,
        MasterFlag = row.MasterFlag, Comment = row.Comment, MemberRowId = row.MemberRowId,
        SourceRowNumber = row.SourceRowNumber, RowOrigin = row.RowOrigin,
        ParentMemberRowId = row.ParentMemberRowId, CategoryFlag = row.CategoryFlag, Nra = row.Nra,
        HccWaiver = row.HccWaiver, WaiverPct = row.WaiverPct
    };

    private static JsonObject ReadClass(JsonNode? value, string expectedClass)
    {
        var obj = value as JsonObject
            ?? throw new InvalidDataException("state_persistence: malformed legacy dataclass.");
        var name = obj["__legacy_class"]?.GetValue<string>()
            ?? throw new InvalidDataException("state_persistence: malformed legacy dataclass.");
        if (!string.Equals(name, expectedClass, StringComparison.Ordinal))
        {
            throw UnknownClass(name);
        }

        return obj["fields"]?.AsObject()
            ?? throw new InvalidDataException("state_persistence: malformed legacy dataclass.");
    }

    private static JsonArray RequireArray(JsonNode? value) =>
        value as JsonArray
        ?? throw new InvalidDataException("state_persistence: malformed legacy list.");

    private static JsonNode? Copy(JsonObject fields, string key) =>
        fields.TryGetPropertyValue(key, out var value) ? value?.DeepClone() : null;

    private static void ValidateFields(JsonObject fields, params string[] expected)
    {
        foreach (var key in fields.Select(pair => pair.Key))
        {
            if (!expected.Contains(key, StringComparer.Ordinal))
            {
                throw new InvalidDataException($"state_persistence: unsupported legacy field '{key}'.");
            }
        }
    }

    private static InvalidDataException UnknownClass(string className) =>
        new($"state_persistence: unknown class '{className}' in saved file - this file may be from a newer/different app version. Cannot reconstruct.");
}
