#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Application.Dashboard;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;

namespace TenderTool.Tests.Dashboard;

public sealed class TenderDashboardProjectorTests
{
    [Fact]
    public void EmptySummaryIsExplicitAndProjectionDoesNotChangeState()
    {
        var state = new AppState();
        var before = state.Summary.DeepClone();

        var result = Project(state);

        Assert.True(result.IsEmpty);
        Assert.Empty(result.Matrix);
        Assert.Empty(result.Mappings);
        Assert.True(JsonNode.DeepEquals(before, state.Summary));
        Assert.Empty(state.Categories.Items);
        Assert.Single(state.Quotes);
    }

    [Fact]
    public void ImportedSummaryProjectsPythonHeaderMatrixAndNotices()
    {
        var state = new AppState
        {
            Summary = JsonNode.Parse(
                """
                {
                  "client": {"fund_name":"Synthetic Fund", "name":"Name",
                    "industry_primary":"Primary", "industry_secondary":"Secondary", "country":"SA"},
                  "metadata": {"broker":{"company":"Broker Co","name":"Broker"}, "is_new_scheme":false},
                  "confidence_summary":{"overall_confidence":"very HIGH"},
                  "category_order":["Staff","Executives","Unmapped"],
                  "tiles":[
                    {"category_name":"Staff","product":"Education Guardian"},
                    {"category_name":"Staff","product":"GLA"},
                    {"category_name":"Executives","product":"group income protection"},
                    {"category_name":"Staff","product":"Unknown product"},
                    {"category_name":"Staff","product":"Unknown product"}
                  ],
                  "name_to_code":{"Staff":1000,"Executives":1001},
                  "quote_variations":[{"label":"Alternative","description":"Optional cover"},{"id":3}],
                  "assumptions_applied":[{"tile_id":"T1","field":"salary","value_assumed":100,"reason":"estimate"}],
                  "human_review_required":[{"category":"check","issue":"Missing","detail":"Review it"}]
                }
                """)!.AsObject()
        };
        state.AddCategory("Renamed");
        var removed = state.AddCategory("Removed")!;
        state.RemoveCategory(removed.Id.Value);
        var before = state.Summary.DeepClone();

        var result = Project(state);

        Assert.False(result.IsEmpty);
        Assert.Equal(
            ["Synthetic Fund", "Broker Co", "Secondary", "SA", "Existing", "3", "3", "Very High"],
            result.Headers.Select(header => header.Value));
        Assert.Equal(["GLA", "GIP", "Education"], result.ProductCodes);
        Assert.Equal(["Staff", "Executives", "Unmapped"], result.Matrix.Select(row => row.Category));
        Assert.True(result.Matrix[0].Products.SetEquals(["GLA", "Education"]));
        Assert.True(result.Matrix[1].Products.SetEquals(["GIP"]));
        Assert.Empty(result.Matrix[2].Products);
        Assert.Equal(["Unknown product"], result.UnrecognizedProducts);
        Assert.Equal(["Renamed   (flag 1000)", "removed (was flag 1001)", "—"],
            result.Mappings.Select(mapping => mapping.Current));
        Assert.Equal(("Alternative", "Optional cover"), (result.Variations[0].Label, result.Variations[0].Detail));
        Assert.Equal("Quote 3", result.Variations[1].Label);
        Assert.Equal(("assumed", "T1: salary — 100 (estimate)"),
            (result.Assumptions[0].Label, result.Assumptions[0].Detail));
        Assert.Equal(("check", "Missing — Review it"),
            (result.Attention[0].Label, result.Attention[0].Detail));
        Assert.True(JsonNode.DeepEquals(before, state.Summary));
        Assert.Equal("Renamed", Assert.Single(state.Categories.Items).Name);
        Assert.Single(state.Quotes);
    }

    [Fact]
    public void MissingOrderUsesFirstSeenTilesButDoesNotGuessCategoryMappings()
    {
        var state = new AppState
        {
            Summary = JsonNode.Parse(
                """
                {
                  "client":{"name":"Fallback", "industry_primary":"Primary"},
                  "metadata":{"broker":{"name":"Person"}, "is_new_scheme":true},
                  "tiles":[{"category_name":" ","product":""},
                           {"category_name":"Team","product":"FC"},
                           {"category_name":"Team","product":"FC"}],
                  "assumptions_applied":["A synthetic assumption"],
                  "human_review_required":["A synthetic issue"]
                }
                """)!.AsObject()
        };
        state.AddCategory("Team");

        var result = Project(state);

        Assert.Equal(["Fallback", "Person", "Primary", "—", "New", "0", "1", "—"],
            result.Headers.Select(header => header.Value));
        Assert.Equal(["Category", "Team"], result.Matrix.Select(row => row.Category));
        Assert.Equal(["?"], result.UnrecognizedProducts);
        Assert.Empty(result.Mappings);
        Assert.Equal("A synthetic assumption", Assert.Single(result.Assumptions).Detail);
        Assert.Equal("A synthetic issue", Assert.Single(result.Attention).Detail);
    }

    [Fact]
    public void MappingWithoutCategoryOrderUsesMapKeysAndDoesNotConvertTextCode()
    {
        var state = new AppState
        {
            Summary = JsonNode.Parse("""{"name_to_code":{"First":1000,"Second":"1000"}}""")!.AsObject()
        };
        state.AddCategory("Current");
        var result = Project(state);
        Assert.Equal(["First", "Second"], result.Mappings.Select(mapping => mapping.Extracted));
        Assert.Equal(["Current   (flag 1000)", "removed (was flag 1000)"],
            result.Mappings.Select(mapping => mapping.Current));
    }

    [Fact]
    public void NullNoticeDetailsMatchPythonWithoutChangingMissingDefaults()
    {
        var state = new AppState
        {
            Summary = JsonNode.Parse(
                """
                {
                  "quote_variations":[{"id":null,"description":0},{}],
                  "assumptions_applied":[{"field":"salary","value_assumed":null,"reason":null},{}],
                  "human_review_required":[{"issue":null,"detail":null},{}]
                }
                """)!.AsObject()
        };
        var result = Project(state);
        Assert.Equal(["Quote None", "Quote "], result.Variations.Select(notice => notice.Label));
        Assert.Equal("", result.Variations[0].Detail);
        Assert.Equal(["tender: salary — None (None)", "tender:  —  ()"],
            result.Assumptions.Select(notice => notice.Detail));
        Assert.Equal(["None — None", " — "], result.Attention.Select(notice => notice.Detail));
    }

    private static TenderDashboardSummary Project(AppState state)
    {
        string[] codes =
        [
            "GLA", "LSDB", "CI", "Spouse - GLA", "Spouse - LSDB", "FC", "GIP", "TIP",
            "Terminal Illness Cover", "Accidental Death", "Accidental Disability", "Dismemberment",
            "Spouses & Children's Income Cover", "Education", "Extended Family Cover"
        ];
        return new TenderDashboardProjector(new ProductRegistry(codes.Select(code => new TestProduct(code))))
            .Project(state);
    }

    private sealed class TestProduct(string code) : Product
    {
        public override string Code => code;
    }
}
