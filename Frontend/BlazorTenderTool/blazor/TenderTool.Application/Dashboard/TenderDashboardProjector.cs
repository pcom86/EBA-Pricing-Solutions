#nullable enable

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using TenderTool.Application.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;

namespace TenderTool.Application.Dashboard;

public sealed class TenderDashboardProjector(ProductRegistry products)
{
    public TenderDashboardSummary Project(AppState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var summary = state.Summary;
        var tiles = TenderJsonReader.ListOfMappings(summary["tiles"], "tiles");
        var order = Strings(summary["category_order"]);
        var matrix = Matrix(tiles, order);
        return new TenderDashboardSummary(
            summary.Count == 0,
            Headers(summary, order.Count, matrix.Codes.Count),
            matrix.Codes, matrix.Rows, matrix.Unknown,
            Mappings(state, order),
            Variations(summary["quote_variations"]),
            Assumptions(summary["assumptions_applied"]),
            Attention(summary["human_review_required"]));
    }

    private (IReadOnlyList<string> Codes, IReadOnlyList<TenderDashboardSummary.MatrixRow> Rows,
        IReadOnlyList<string> Unknown) Matrix(IReadOnlyList<JsonObject> tiles, IReadOnlyList<string> order)
    {
        var selected = new HashSet<string>(StringComparer.Ordinal);
        var unknown = new List<string>();
        var cells = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var tile in tiles)
        {
            var category = Text(tile["category_name"]).Trim();
            if (category.Length == 0) category = "Category";
            if (!cells.TryGetValue(category, out var set))
                cells.Add(category, set = new HashSet<string>(StringComparer.Ordinal));
            var raw = Text(tile["product"]);
            var product = products.Resolve(raw).Product;
            if (product is null)
            {
                var name = raw.Length == 0 ? "?" : raw;
                if (!unknown.Contains(name, StringComparer.Ordinal)) unknown.Add(name);
            }
            else
            {
                selected.Add(product.Code);
                set.Add(product.Code);
            }
        }
        var codes = products.Products.Select(product => product.Code).Where(selected.Contains).ToArray();
        var categories = order.Count == 0 ? cells.Keys.ToArray() : order;
        var rows = categories.Select(name => new TenderDashboardSummary.MatrixRow(
            name, cells.TryGetValue(name, out var set) ? set : new HashSet<string>(StringComparer.Ordinal))).ToArray();
        return (codes, rows, unknown);
    }

    private static IReadOnlyList<TenderDashboardSummary.Header> Headers(
        JsonObject summary, int categoryCount, int productCount)
    {
        var client = TenderJsonReader.Mapping(summary["client"], "client");
        var metadata = TenderJsonReader.Mapping(summary["metadata"], "metadata");
        var broker = TenderJsonReader.Mapping(metadata["broker"], "metadata.broker");
        var confidence = TenderJsonReader.Mapping(summary["confidence_summary"], "confidence_summary");
        var newScheme = metadata["is_new_scheme"];
        var scheme = IsTruthy(newScheme) ? "New" :
            newScheme?.GetValueKind() == JsonValueKind.False ? "Existing" : "—";
        var confidenceText = Text(confidence["overall_confidence"]);
        return
        [
            new("Fund", First(client["fund_name"], client["name"])),
            new("Broker", First(broker["company"], broker["name"])),
            new("Industry", First(client["industry_secondary"], client["industry_primary"])),
            new("Location", First(client["country"])),
            new("New / existing", scheme),
            new("Categories extracted", categoryCount.ToString(CultureInfo.InvariantCulture)),
            new("Products extracted", productCount.ToString(CultureInfo.InvariantCulture)),
            new("Confidence", confidenceText.Length == 0 ? "—" :
                CultureInfo.InvariantCulture.TextInfo.ToTitleCase(confidenceText.ToLowerInvariant()))
        ];
    }

    private static IReadOnlyList<TenderDashboardSummary.Mapping> Mappings(
        AppState state, IReadOnlyList<string> order)
    {
        var mapping = TenderJsonReader.Mapping(state.Summary["name_to_code"], "name_to_code");
        var names = order.Count == 0 ? mapping.Select(pair => pair.Key).ToArray() : order;
        return names.Select(name =>
        {
            var value = mapping[name];
            if (value is null) return new TenderDashboardSummary.Mapping(name, "—");
            var code = Text(value);
            var category = value.GetValueKind() == JsonValueKind.Number &&
                int.TryParse(code, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                ? state.Categories.Items.FirstOrDefault(item => item.Id.Value == number) : null;
            var current = category is null
                ? $"removed (was flag {code})"
                : $"{(category.Name.Length == 0 ? $"Category {code}" : category.Name)}   (flag {code})";
            return new TenderDashboardSummary.Mapping(name, current);
        }).ToArray();
    }

    private static IReadOnlyList<TenderDashboardSummary.Notice> Variations(JsonNode? node) =>
        TenderJsonReader.ListOfMappings(node, "quote_variations").Select(item =>
            new TenderDashboardSummary.Notice(
                IsTruthy(item["label"]) ? Text(item["label"]) : $"Quote {DetailText(item, "id")}",
                IsTruthy(item["description"]) ? Text(item["description"]) : "")).ToArray();

    private static IReadOnlyList<TenderDashboardSummary.Notice> Assumptions(JsonNode? node) =>
        TenderJsonReader.ListOfAny(node, "assumptions_applied").Select(item =>
            item is JsonObject entry
                ? new TenderDashboardSummary.Notice("assumed",
                    $"{(IsTruthy(entry["tile_id"]) ? Text(entry["tile_id"]) : "tender")}: {DetailText(entry, "field")} — {DetailText(entry, "value_assumed")} ({DetailText(entry, "reason")})")
                : new TenderDashboardSummary.Notice("assumed", Text(item))).ToArray();

    private static IReadOnlyList<TenderDashboardSummary.Notice> Attention(JsonNode? node) =>
        TenderJsonReader.ListOfAny(node, "human_review_required").Select(item =>
            item is JsonObject entry
                ? new TenderDashboardSummary.Notice(
                    IsTruthy(entry["category"]) ? Text(entry["category"]) : "review",
                    $"{DetailText(entry, "issue")} — {DetailText(entry, "detail")}")
                : new TenderDashboardSummary.Notice("review", Text(item))).ToArray();

    private static string DetailText(JsonObject value, string key) =>
        value.ContainsKey(key) && value[key] is null ? "None" : Text(value[key]);

    private static IReadOnlyList<string> Strings(JsonNode? node)
    {
        if (node is null) return [];
        if (node is not JsonArray array)
            throw new TenderImportException("'category_order' must be a JSON array.");
        return array.Select(Text).ToArray();
    }

    private static string First(params JsonNode?[] values) =>
        values.FirstOrDefault(IsTruthy) is { } value ? Text(value) : "—";

    private static bool IsTruthy(JsonNode? value) => value?.GetValueKind() switch
    {
        null or JsonValueKind.Null or JsonValueKind.False => false,
        JsonValueKind.String => Text(value).Length != 0,
        JsonValueKind.Number => value.ToJsonString() != "0",
        JsonValueKind.Array => value.AsArray().Count != 0,
        JsonValueKind.Object => value.AsObject().Count != 0,
        _ => true
    };

    private static string Text(JsonNode? value) => value?.GetValueKind() switch
    {
        null or JsonValueKind.Null => "",
        JsonValueKind.True => "True",
        JsonValueKind.False => "False",
        JsonValueKind.String => value.GetValue<string>(),
        _ => value.ToJsonString()
    };
}
