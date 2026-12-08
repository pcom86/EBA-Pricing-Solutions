#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Application.Import;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Import;

public sealed class ImporterQuoteTests
{
    [Fact]
    public void ApplyingImportReplacesExistingQuoteDataAndSetsNamesNumbersAndActiveIndex()
    {
        var state = new AppState(ImporterTests.CreateProductRegistry());
        var category = state.AddCategory("Old category")!;
        AddOldData(state.ActiveQuote, category.Id);
        var secondQuote = state.AddQuote();
        AddOldData(secondQuote, category.Id);
        state.SetActive(1);

        var import = ImporterTests.CreateImporter().ImportTenderJson(
            """
            {
              "tender_metadata": { "renewal_date": "2026-03-01" },
              "client": { "name": "New scheme", "country": "South Africa" },
              "quote_variations_requested": [
                { "label": " Current " },
                { "label": " Proposed " },
                { "label": "Third" },
                { "label": "Fourth" },
                { "label": "Fifth" },
                { "label": "Sixth" },
                { "label": "Ignored seventh" }
              ],
              "category_tiles": [
                { "product": "GLA", "category_name": "A", "fields": {} },
                { "product": "GLA", "category_name": "B", "fields": {} }
              ],
              "confidence_summary": { "overall_confidence": "high" }
            }
            """);

        TenderImporter.ApplySchemeAndQuotes(state, import);

        Assert.Equal(6, state.Quotes.Count);
        Assert.Equal(0, state.ActiveIndex);
        Assert.Equal(
            new[] { "A", "B" },
            state.Categories.Items.Select(item => item.Name));
        Assert.Equal("Current", state.Quotes[0].Name);
        Assert.Equal("Proposed", state.Quotes[1].Name);
        Assert.Equal("Third", state.Quotes[2].Name);
        Assert.Equal(1, state.Quotes[0].Scheme.Details.QuoteNumber);
        Assert.Equal(6, state.Quotes[5].Scheme.Details.QuoteNumber);
        Assert.All(state.Quotes, quote =>
        {
            Assert.Equal("New scheme", quote.Scheme.Details.SchemeName);
            Assert.Empty(quote.Members.GetSheetRows("Master Sheet"));
            Assert.Null(quote.Benefits.GetBenefitCell("GLA", category.Id));
            Assert.Empty(quote.Benefits.ProductCodes);
        });
        Assert.Equal(
            "high",
            state.Summary["confidence_summary"]?["overall_confidence"]?.GetValue<string>());
    }

    [Fact]
    public void ApplyingImportWithNoVariationsLeavesOneFreshQuote()
    {
        var state = new AppState(ImporterTests.CreateProductRegistry());
        state.AddQuote();
        var import = ImporterTests.CreateImporter().ImportTenderJson("{}");

        TenderImporter.ApplySchemeAndQuotes(state, import);

        Assert.Single(state.Quotes);
        Assert.Equal(0, state.ActiveIndex);
        Assert.Equal("Quote 1", state.Quotes[0].Name);
        Assert.Equal(1, state.Quotes[0].Scheme.Details.QuoteNumber);
        Assert.Empty(state.Summary["quote_variations"]!.AsArray());
    }

    [Fact]
    public void ApplyingAssignmentsReusesSlotsAndOnlyChangesRequestedQuotes()
    {
        var importer = ImporterTests.CreateImporter();
        var state = new AppState(ImporterTests.CreateProductRegistry());
        var firstCategory = state.AddCategory("Existing A")!;
        state.AddCategory("Existing B");
        var firstQuote = state.ActiveQuote;
        var secondQuote = state.AddQuote();
        firstQuote.SetAllocated("GLA", firstCategory.Id, true);
        secondQuote.SetAllocated("GLA", firstCategory.Id, true);
        firstQuote.SetAllocated("LSDB", firstCategory.Id, true);
        var imported = importer.ImportTenderJson(
            """
            {
              "category_tiles": [
                { "product": "Education Guardian", "category_name": "A", "fields": {} },
                { "product": "GLA", "category_name": "B", "fields": {} },
                { "product": "GLA", "category_name": "A", "fields": {} }
              ]
            }
            """);
        var assignment = new SuggestedTenderAssignment
        {
            SlotCount = 2,
            SlotOfTile = new int?[] { 1, 0, 1 },
            VariantOfProduct = new Dictionary<string, string> { ["Education"] = "eac" }
        };

        importer.ApplyAssignments(state, imported, assignment, createSlots: false, [firstQuote]);

        Assert.Equal(new[] { "B", "A" }, state.Categories.Items.Select(category => category.Name));
        Assert.True(firstQuote.CategoryState.AllocatedCategoriesFor("GLA")
            .SetEquals(state.Categories.Codes));
        Assert.True(secondQuote.IsAllocated("GLA", firstCategory.Id));
        Assert.True(firstQuote.IsAllocated("LSDB", firstCategory.Id));
        var educationCategory = state.Categories.Items[1].Id;
        var education = Assert.IsAssignableFrom<IProductCategoryData>(
            firstQuote.Benefit("Education", educationCategory));
        Assert.Equal("eac", education.Variant);
        Assert.Equal(
            state.Categories.Items[1].Id.Value,
            state.Summary["name_to_code"]?["A"]?.GetValue<int>());
        Assert.Equal(
            state.Categories.Items[0].Id.Value,
            state.Summary["name_to_code"]?["B"]?.GetValue<int>());
    }

    [Fact]
    public void ApplyingQuoteMatrixCopiesDetailsAndLocksOnlyAssignedCells()
    {
        var importer = ImporterTests.CreateImporter();
        var state = new AppState(ImporterTests.CreateProductRegistry());
        var oldCategory = state.AddCategory("Old")!;
        var firstQuote = state.ActiveQuote;
        var secondQuote = state.AddQuote();
        firstQuote.SetAllocated("CI", oldCategory.Id, true);
        firstQuote.SetLocked("CI", oldCategory.Id, true);
        var imported = importer.ImportTenderJson(
            """
            {
              "category_tiles": [
                { "product": "Extended Family Cover", "category_name": "A", "fields": { "parents": "Yes" } },
                { "product": "Extended Family Cover", "category_name": "B", "fields": { "parents": "No" } },
                { "product": "GLA", "category_name": "C", "fields": {} }
              ]
            }
            """);
        var assignments = new TenderQuoteAssignments
        {
            SlotCount = 2,
            SlotByQuote =
            [
                new int?[] { 0, 1, 9 },
                new int?[] { 0 }
            ],
            VariantByQuote = [new Dictionary<string, string>()]
        };

        importer.ApplyQuoteAssignments(state, imported, assignments);

        var firstId = state.Categories.Items[0].Id;
        var secondId = state.Categories.Items[1].Id;
        var firstDetail = Assert.IsType<ExtFcBenefit>(
            firstQuote.Benefits.GetBenefitDetail("Extended Family Cover", firstId));
        var secondDetail = Assert.IsType<ExtFcBenefit>(
            secondQuote.Benefits.GetBenefitDetail("Extended Family Cover", firstId));
        Assert.Equal("Yes", firstDetail.ExtParentsSelected);
        Assert.NotSame(firstDetail, secondDetail);
        Assert.Equal("No", Assert.IsType<ExtFcBenefit>(
            firstQuote.Benefits.GetBenefitDetail("Extended Family Cover", secondId))
            .ExtParentsSelected);
        Assert.True(firstQuote.IsLocked("Extended Family Cover", firstId));
        Assert.True(firstQuote.IsLocked("Extended Family Cover", secondId));
        Assert.True(secondQuote.IsLocked("Extended Family Cover", firstId));
        Assert.False(secondQuote.IsLocked("Extended Family Cover", secondId));
        Assert.False(firstQuote.IsLocked("CI", oldCategory.Id));
        Assert.True(firstQuote.IsAllocated("CI", oldCategory.Id));
        Assert.False(firstQuote.IsAllocated("GLA", firstId));
        Assert.Equal(
            firstId.Value,
            state.Summary["name_to_code"]?["A"]?.GetValue<int>());
    }

    [Fact]
    public void ApplyingImportAppliesSuggestedAllocationsToEveryFreshQuote()
    {
        var importer = ImporterTests.CreateImporter();
        var state = new AppState(ImporterTests.CreateProductRegistry());
        var imported = importer.ImportTenderJson(
            """
            {
              "tender_metadata": { "renewal_date": "2026-03-01" },
              "client": { "name": "Imported scheme" },
              "quote_variations_requested": [
                { "label": "Current" },
                { "label": "Proposed" }
              ],
              "category_tiles": [
                { "product": "GLA", "category_name": "A" },
                { "product": "Standalone LSDB", "category_name": "B", "suggested_quote_ids": [2] }
              ]
            }
            """);

        importer.ApplyToState(state, imported);

        Assert.Equal(2, state.Quotes.Count);
        Assert.All(state.Quotes, quote =>
        {
            Assert.Equal("Imported scheme", quote.Scheme.Details.SchemeName);
            Assert.Single(quote.CategoryState.AllocatedCategoriesFor("GLA"));
            Assert.Single(quote.CategoryState.AllocatedCategoriesFor("LSDB"));
        });
        Assert.Equal(new[] { "A", "B" }, state.Categories.Items.Select(category => category.Name));
    }

    private static void AddOldData(Quote quote, CategoryId categoryId)
    {
        quote.Benefits.SetBenefitCell("GLA", categoryId, new OldBenefit());
        quote.Members.SetSheetRows("Master Sheet", [new MemberRow { Name = "Old member" }]);
    }

    private sealed record OldBenefit : IBenefitValue
    {
        public IBenefitValue Copy() => this with { };
    }
}
