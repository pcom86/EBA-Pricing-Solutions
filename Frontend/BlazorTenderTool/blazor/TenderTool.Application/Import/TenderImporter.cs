#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Import;

public sealed class TenderImporter
{
    private readonly ProductRegistry _products;
    private readonly TimeProvider _timeProvider;

    public TenderImporter(ProductRegistry products, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(products);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _products = products;
        _timeProvider = timeProvider;
    }

    public TenderImportResult ImportTenderJson(string text)
    {
        var root = TenderJsonReader.ParseRoot(text);
        var metadata = TenderJsonReader.Mapping(root["tender_metadata"], "tender_metadata");
        var client = TenderJsonReader.Mapping(root["client"], "client");
        var tiles = TenderJsonReader.ValidatedTiles(root["category_tiles"]);
        var variations = BuildQuoteVariations(root["quote_variations_requested"]);
        var categories = BuildCategoryNames(tiles);
        var allocations = BuildAllocations(tiles, out var skipped);
        var summary = TenderSummaryBuilder.BuildSummary(
            CreateSummaryInput(root, tiles, variations, categories));

        return new TenderImportResult
        {
            Scheme = TenderSchemeInputs.BuildSchemeInputs(
                metadata,
                client,
                DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime)),
            CategoryNames = categories,
            Allocations = allocations,
            QuoteVariations = variations,
            Summary = summary,
            Skipped = skipped
        };
    }

    private static TenderSummaryBuilder.SummaryInput CreateSummaryInput(
        JsonObject root,
        IReadOnlyList<TenderTile> tiles,
        IReadOnlyList<TenderQuoteVariation> variations,
        IReadOnlyList<string> categories)
    {
        return new TenderSummaryBuilder.SummaryInput
        {
            Metadata = TenderJsonReader.Mapping(root["tender_metadata"], "tender_metadata"),
            Client = TenderJsonReader.Mapping(root["client"], "client"),
            UnderwritingTerms = TenderJsonReader.Mapping(
                root["underwriting_terms"],
                "underwriting_terms"),
            RateBasis = TenderJsonReader.Mapping(root["rate_basis"], "rate_basis"),
            QuoteVariations = variations,
            AssumptionsApplied = TenderJsonReader.ListOfAny(
                root["assumptions_applied"],
                "assumptions_applied"),
            HumanReviewRequired = TenderJsonReader.ListOfAny(
                root["human_review_required"],
                "human_review_required"),
            OutOfScopeNotes = TenderJsonReader.ListOfAny(
                root["out_of_scope_notes"],
                "out_of_scope_notes"),
            ConfidenceSummary = TenderJsonReader.Mapping(
                root["confidence_summary"],
                "confidence_summary"),
            Tiles = tiles,
            CategoryOrder = categories
        };
    }

    public TenderImportResult ImportFromTiles(IReadOnlyList<TenderTile> tiles)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var allocations = BuildAllocations(tiles, out var skipped);
        var categories = allocations
            .Select(allocation => allocation.CategoryName)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return new TenderImportResult
        {
            Scheme = new SchemeInputs(),
            CategoryNames = categories,
            Allocations = allocations,
            QuoteVariations = [],
            Summary = [],
            Skipped = skipped
        };
    }

    public static SuggestedTenderAssignment SuggestedAssignment(TenderImportResult import) =>
        SuggestedTenderAssignment.FromImport(import);

    public static TenderQuoteAssignments SuggestedQuoteMatrix(
        TenderImportResult import,
        int quoteCount) =>
            TenderQuoteAssignments.FromImport(import, quoteCount);

    public static void ApplySchemeAndQuotes(AppState state, TenderImportResult import)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(import);
        ResetCategories(state, import.CategoryNames);
        ReplaceQuotes(state, import);
        state.Summary = (JsonObject)import.Summary.DeepClone();
    }

    public void ApplyAssignments(
        AppState state,
        TenderImportResult import,
        SuggestedTenderAssignment assignment,
        bool createSlots = true,
        IReadOnlyList<Quote>? quotes = null)
    {
        TenderAssignmentApplier.Apply(
            state,
            import,
            assignment,
            _products,
            new TenderAssignmentApplier.AssignmentOptions(createSlots, quotes));
    }

    public void ApplyQuoteAssignments(
        AppState state,
        TenderImportResult import,
        TenderQuoteAssignments assignments)
    {
        TenderAssignmentApplier.ApplyQuoteMatrix(state, import, assignments, _products);
    }

    public void ApplyToState(AppState state, TenderImportResult import)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(import);
        var scheme = TenderSchemeInputs.ToScheme(import.Scheme);
        state.Scheme = scheme;
        ApplySchemeAndQuotes(state, import);
        state.Scheme = scheme;
        ApplyAssignments(
            state,
            import,
            SuggestedAssignment(import),
            createSlots: true,
            quotes: state.Quotes);
    }

    private static IReadOnlyList<TenderQuoteVariation> BuildQuoteVariations(JsonNode? value) =>
        TenderJsonReader.ListOfMappings(value, "quote_variations_requested")
            .Select(variation => new TenderQuoteVariation
            {
                Label = TenderCoercion.IsTruthy(variation["label"])
                    ? TenderCoercion.PythonString(variation["label"])
                    : string.Empty,
                Values = (JsonObject)variation.DeepClone()
            })
            .ToArray();

    private static IReadOnlyList<string> BuildCategoryNames(
        IReadOnlyList<TenderTile> tiles)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tile in tiles)
        {
            var name = CategoryName(tile);
            if (seen.Add(name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    private IReadOnlyList<TenderAllocation> BuildAllocations(
        IReadOnlyList<TenderTile> tiles,
        out IReadOnlyList<string> skipped)
    {
        var allocations = new List<TenderAllocation>();
        var skippedProducts = new List<string>();
        foreach (var tile in tiles)
        {
            var allocation = BuildAllocation(tile, skippedProducts);
            if (allocation is not null)
            {
                allocations.Add(allocation);
            }
        }

        skipped = skippedProducts;
        return allocations;
    }

    private TenderAllocation? BuildAllocation(
        TenderTile tile,
        ICollection<string> skipped)
    {
        var productName = tile.Product?.GetValue<string>();
        var (product, aliasVariant) = _products.Resolve(productName);
        if (product is null)
        {
            skipped.Add(TenderCoercion.PythonString(tile.Product));
            return null;
        }

        var variant = TenderCoercion.VariantFrom(tile) ?? aliasVariant;
        var fields = TenderCoercion.ProductFieldValues(tile);
        var benefit = product.FromTile(fields);
        if (benefit.HasVariantField && !string.IsNullOrEmpty(variant))
        {
            benefit.Variant = variant;
        }

        return new TenderAllocation
        {
            Code = product.Code,
            Variant = variant,
            CategoryName = CategoryName(tile),
            QuoteIds = tile.SuggestedQuoteIds,
            Fields = fields,
            Benefit = benefit,
            Detail = DetailFromTile(product.Code, tile)
        };
    }

    private static string CategoryName(TenderTile tile)
    {
        var text = TenderCoercion.IsTruthy(tile.CategoryName)
            ? TenderCoercion.PythonString(tile.CategoryName)
            : string.Empty;
        return text.Trim() is { Length: > 0 } name ? name : "Category";
    }

    private static IBenefitValue? DetailFromTile(string code, TenderTile tile)
    {
        if (code != "Extended Family Cover" || !tile.Fields.ContainsKey("parents"))
        {
            return null;
        }

        var detail = BenefitDetailFactory.NewDetail(code) as ExtFcBenefit
            ?? throw new InvalidOperationException(
                "Extended Family Cover has no benefit-detail model.");
        detail.ExtParentsSelected = TenderCoercion.AsBool(tile.Fields["parents"])
            ? "Yes"
            : "No";
        return detail;
    }

    private static void ResetCategories(AppState state, IReadOnlyList<string> names)
    {
        while (state.Categories.Count > 0)
        {
            state.RemoveCategory(state.Categories.Items[^1].Id.Value);
        }

        foreach (var name in names)
        {
            state.AddCategory(name);
        }
    }

    private static void ReplaceQuotes(AppState state, TenderImportResult import)
    {
        while (state.Quotes.Count > 1)
        {
            state.RemoveQuote(state.Quotes.Count - 1);
        }

        state.AddQuote();
        state.RemoveQuote(0);

        var scheme = TenderSchemeInputs.ToScheme(import.Scheme);
        var quoteCount = Math.Clamp(
            import.QuoteVariations.Count == 0 ? 1 : import.QuoteVariations.Count,
            1,
            TenderState.MaxQuotes);
        for (var index = 0; index < quoteCount; index++)
        {
            var quote = index == 0 ? state.Quotes[0] : state.AddQuote();
            var label = index < import.QuoteVariations.Count
                ? import.QuoteVariations[index].Label.Trim()
                : string.Empty;
            quote.Rename(label.Length > 0 ? label : $"Quote {index + 1}");
            quote.SetScheme(scheme with
            {
                Details = scheme.Details with { QuoteNumber = index + 1 }
            });
        }

        state.SetActive(0);
    }
}
