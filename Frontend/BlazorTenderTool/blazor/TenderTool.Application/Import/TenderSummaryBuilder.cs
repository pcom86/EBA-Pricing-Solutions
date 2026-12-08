#nullable enable

using System.Text.Json.Nodes;

namespace TenderTool.Application.Import;

public static class TenderSummaryBuilder
{
    public sealed record SummaryInput
    {
        public JsonObject Metadata { get; init; } = [];

        public JsonObject Client { get; init; } = [];

        public JsonObject UnderwritingTerms { get; init; } = [];

        public JsonObject RateBasis { get; init; } = [];

        public IReadOnlyList<TenderQuoteVariation> QuoteVariations { get; init; } = [];

        public JsonArray AssumptionsApplied { get; init; } = [];

        public JsonArray HumanReviewRequired { get; init; } = [];

        public JsonArray OutOfScopeNotes { get; init; } = [];

        public JsonObject ConfidenceSummary { get; init; } = [];

        public IReadOnlyList<TenderTile> Tiles { get; init; } = [];

        public IReadOnlyList<string> CategoryOrder { get; init; } = [];
    }

    public static JsonObject BuildSummary(SummaryInput input) =>
        new()
        {
            ["metadata"] = input.Metadata.DeepClone(),
            ["client"] = input.Client.DeepClone(),
            ["underwriting_terms"] = input.UnderwritingTerms.DeepClone(),
            ["rate_basis"] = input.RateBasis.DeepClone(),
            ["quote_variations"] = CloneNodes(
                input.QuoteVariations.Select(variation => variation.Values)),
            ["assumptions_applied"] = input.AssumptionsApplied.DeepClone(),
            ["human_review_required"] = input.HumanReviewRequired.DeepClone(),
            ["out_of_scope_notes"] = input.OutOfScopeNotes.DeepClone(),
            ["confidence_summary"] = input.ConfidenceSummary.DeepClone(),
            ["tiles"] = CloneNodes(input.Tiles.Select(tile => tile.Values)),
            ["category_order"] = new JsonArray(input.CategoryOrder
                .Select(name => (JsonNode?)JsonValue.Create(name))
                .ToArray())
        };

    private static JsonArray CloneNodes(IEnumerable<JsonNode?> nodes) =>
        new(nodes.Select(node => node?.DeepClone()).ToArray());
}
