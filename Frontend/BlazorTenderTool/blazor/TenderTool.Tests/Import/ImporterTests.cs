#nullable enable

using System.Numerics;
using System.Text.Json.Nodes;
using TenderTool.Application.Import;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Products;

namespace TenderTool.Tests.Import;

public sealed class ImporterTests
{
    private static readonly string[] ProductCodes =
    [
        "GLA",
        "LSDB",
        "CI",
        "Spouse - GLA",
        "Spouse - LSDB",
        "FC",
        "GIP",
        "TIP",
        "Terminal Illness Cover",
        "Accidental Death",
        "Accidental Disability",
        "Dismemberment",
        "Spouses & Children's Income Cover",
        "Education",
        "Extended Family Cover"
    ];

    [Fact]
    public void ImportTenderJsonBuildsSchemeCategoriesAllocationsAndSummary()
    {
        var importer = CreateImporter();
        var result = importer.ImportTenderJson(
            """
            {
              "tender_metadata": {
                "tender_name": "Fallback",
                "broker": { "company": "Broker Co" },
                "renewal_date": "not a date",
                "due_date": "2026-04-15"
              },
              "client": {
                "name": "",
                "fund_name": "Client Fund",
                "country": "South Africa",
                "industry_primary": "",
                "industry": "Manufacturing",
                "industry_secondary": "Food"
              },
              "quote_variations_requested": [
                { "label": "Quote A" },
                { "label": " Quote B " }
              ],
              "category_tiles": [
                {
                  "product": "GLA",
                  "category_name": " Staff ",
                  "suggested_quote_ids": ["2", "2", 1.0],
                  "fields": {
                    "benefit_multiple": 3.0,
                    "include_conversion_option": true
                  }
                },
                { "product": "unknown product", "category_name": "", "fields": {} },
                { "product": "Educate a Child", "category_name": "Staff", "fields": {} }
              ],
              "assumptions_applied": "one assumption",
              "human_review_required": [],
              "out_of_scope_notes": {},
              "confidence_summary": { "overall_confidence": "high" }
            }
            """);

        Assert.Equal("Client Fund", result.Scheme.SchemeName);
        Assert.Equal("Broker Co", result.Scheme.Broker);
        Assert.Equal("South Africa", result.Scheme.Country);
        Assert.Equal("Manufacturing", result.Scheme.Industry);
        Assert.Equal("Food", result.Scheme.SecondaryIndustry);
        Assert.Equal(new DateOnly(2026, 4, 15), result.Scheme.Commencement);
        Assert.Equal(result.Scheme.Commencement, result.Scheme.CalcDate);
        Assert.Equal(new[] { "Staff", "Category" }, result.CategoryNames);
        Assert.Equal(new[] { "unknown product" }, result.Skipped);
        Assert.Equal(2, result.Allocations.Count);

        var gla = result.Allocations[0];
        Assert.Equal("GLA", gla.Code);
        Assert.Equal(new[] { new BigInteger(2), new BigInteger(1) }, gla.QuoteIds);
        var glaBenefit = Assert.IsType<ImportTestCategory>(gla.Benefit);
        Assert.Equal(ProductFieldValueKind.Number, glaBenefit.Values["benefit_multiple"]?.Kind);
        Assert.Equal(3m, glaBenefit.Values["benefit_multiple"]?.NumberValue);
        Assert.Equal(ProductFieldValueKind.Boolean, glaBenefit.Values["include_conversion_option"]?.Kind);
        Assert.Equal("eac", result.Allocations[1].Variant);
        Assert.Null(result.Allocations[0].Detail);

        var summaryTiles = (JsonArray)result.Summary["tiles"]!;
        var normalizedIds = (JsonArray)((JsonObject)summaryTiles[0]!)["suggested_quote_ids"]!;
        Assert.Equal(new[] { "2", "1" }, normalizedIds.Select(node => node!.ToJsonString()));
        Assert.Equal("high", result.Summary["confidence_summary"]?["overall_confidence"]?.GetValue<string>());
        Assert.Single((JsonArray)result.Summary["assumptions_applied"]!);
    }

    [Fact]
    public void ImportFromTilesCreatesAllocationsAndSuggestedAssignmentInFirstSeenOrder()
    {
        var tiles = TenderJsonReader.ValidatedTiles(JsonNode.Parse(
            """
            [
              { "product": "Education Guardian", "category_name": "Executives", "fields": {} },
              { "product": "GLA", "category_name": "", "fields": {} },
              { "product": "Education", "category_name": "Staff", "fields": {} },
              { "product": "not registered", "category_name": "Skipped", "fields": {} }
            ]
            """));
        var imported = CreateImporter().ImportFromTiles(tiles);

        Assert.Equal(new[] { "Executives", "Category", "Staff" }, imported.CategoryNames);
        Assert.Equal(new[] { "not registered" }, imported.Skipped);
        Assert.Empty(imported.QuoteVariations);
        Assert.Empty(imported.Summary);

        var assignment = TenderImporter.SuggestedAssignment(imported);
        Assert.Equal(3, assignment.SlotCount);
        Assert.Equal(new int?[] { 0, 1, 2 }, assignment.SlotOfTile);
        Assert.Equal("guardian", assignment.VariantOfProduct["Education"]);
    }

    [Fact]
    public void SuggestedQuoteMatrixUsesQuoteIdsAndDefaultsEmptyIdsToEveryQuote()
    {
        var imported = CreateImporter().ImportTenderJson(
            """
            {
              "category_tiles": [
                { "product": "Standalone LSDB", "category_name": "A", "suggested_quote_ids": [2] },
                { "product": "GLA", "category_name": "B", "suggested_quote_ids": [] },
                { "product": "Education Guardian", "category_name": "A", "suggested_quote_ids": [3] }
              ]
            }
            """);

        var matrix = TenderImporter.SuggestedQuoteMatrix(imported, 3);

        Assert.Equal(2, matrix.SlotCount);
        Assert.Equal(new int?[] { null, 1, null }, matrix.SlotByQuote[0]);
        Assert.Equal(new int?[] { 0, 1, null }, matrix.SlotByQuote[1]);
        Assert.Equal(new int?[] { null, 1, 0 }, matrix.SlotByQuote[2]);
        Assert.Equal("standalone", matrix.VariantByQuote[0]["LSDB"]);
        Assert.Equal("guardian", matrix.VariantByQuote[2]["Education"]);
    }

    [Fact]
    public void ExtendedFamilyParentsFieldCreatesOnlyTheSupportedRichDetail()
    {
        var tiles = TenderJsonReader.ValidatedTiles(JsonNode.Parse(
            """
            [
              { "product": "Extended Family Cover", "fields": { "parents": "Yes" } },
              { "product": "Extended Family Cover", "fields": {} }
            ]
            """));
        var imported = CreateImporter().ImportFromTiles(tiles);

        var detail = Assert.IsType<ExtFcBenefit>(imported.Allocations[0].Detail);
        Assert.Equal("Yes", detail.ExtParentsSelected);
        Assert.Null(imported.Allocations[1].Detail);
    }

    internal static TenderImporter CreateImporter() =>
        new(CreateProductRegistry(), TimeProvider.System);

    internal static ProductRegistry CreateProductRegistry() =>
        new(ProductCodes.Select(code => new ImportTestProduct(code)));

    private sealed class ImportTestProduct(string code) : Product
    {
        public override string Code => code;

        public override IProductCategoryData New() =>
            new ImportTestCategory(code is "LSDB" or "Education");

        public override IProductCategoryData FromTile(
            IReadOnlyDictionary<string, ProductFieldValue?> tile)
        {
            var category = new ImportTestCategory(code is "LSDB" or "Education");
            foreach (var (key, value) in tile)
            {
                category.SetFieldValue(key, value);
            }

            return category;
        }
    }

    private sealed class ImportTestCategory(bool hasVariantField) : IProductCategoryData
    {
        private readonly Dictionary<string, ProductFieldValue?> _values =
            new(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, ProductFieldValue?> Values => _values;

        public bool HasVariantField => hasVariantField;

        public string? Variant { get; set; }

        public bool HasField(string key) => _values.ContainsKey(key);

        public void SetFieldValue(string key, ProductFieldValue? value) =>
            _values[key] = value;
    }
}
