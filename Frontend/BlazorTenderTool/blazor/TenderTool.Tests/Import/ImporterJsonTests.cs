#nullable enable

using System.Numerics;
using System.Text.Json;
using TenderTool.Application.Import;

namespace TenderTool.Tests.Import;

public sealed class ImporterJsonTests
{
    [Fact]
    public void ParseErrorsUseTheRequiredPrefixAndKeepTheJsonCause()
    {
        var exception = Assert.Throws<TenderImportException>(
            () => ImporterTests.CreateImporter().ImportTenderJson("{"));

        Assert.StartsWith("Could not parse JSON: ", exception.Message, StringComparison.Ordinal);
        Assert.True(exception.Message.Length > "Could not parse JSON: ".Length);
        Assert.IsAssignableFrom<JsonException>(exception.InnerException);
    }

    [Fact]
    public void RejectsNonObjectRootsAndNamesMalformedShapes()
    {
        var importer = ImporterTests.CreateImporter();
        var rootException = Assert.Throws<TenderImportException>(
            () => importer.ImportTenderJson("[]"));
        Assert.Equal("Top-level JSON must be an object.", rootException.Message);

        var mappingException = Assert.Throws<TenderImportException>(
            () => importer.ImportTenderJson("""{"client":[1]}"""));
        Assert.Equal(
            "'client' must be a JSON object, but it is an array.",
            mappingException.Message);

        var entriesException = Assert.Throws<TenderImportException>(
            () => importer.ImportTenderJson("""{"category_tiles":["GLA",4]}"""));
        Assert.Equal(
            "Every entry of 'category_tiles' must be a JSON object; entry #1 is a string "
            + "(2 invalid entries in total).",
            entriesException.Message);

        var productException = Assert.Throws<TenderImportException>(
            () => importer.ImportTenderJson(
                """{"category_tiles":[{"product":{"code":"GLA"}}]}"""));
        Assert.Equal(
            "category_tiles entry #1: 'product' must be text, but it is an object.",
            productException.Message);
    }

    [Fact]
    public void EmptyLegacyValuesAreToleratedByObjectAndArrayHelpers()
    {
        var result = ImporterTests.CreateImporter().ImportTenderJson(
            """
            {
              "tender_metadata": "",
              "client": [],
              "category_tiles": "",
              "quote_variations_requested": {},
              "assumptions_applied": {},
              "human_review_required": "",
              "out_of_scope_notes": [],
              "confidence_summary": ""
            }
            """);

        Assert.Empty(result.CategoryNames);
        Assert.Empty(result.Allocations);
        Assert.Empty(result.QuoteVariations);
        Assert.Empty(result.Summary["assumptions_applied"]!.AsArray());
        Assert.Empty(result.Summary["human_review_required"]!.AsArray());
    }

    [Fact]
    public void NormalizesQuoteIdsFromDelimitedStringsArraysAndNumbers()
    {
        var result = ImporterTests.CreateImporter().ImportTenderJson(
            """
            {
              "category_tiles": [
                { "product": "GLA", "suggested_quote_ids": "1, 2; 1" },
                { "product": "GLA", "suggested_quote_ids": ["2", "3"] },
                { "product": "GLA", "suggested_quote_ids": [3.0, "3"] },
                { "product": "GLA", "suggested_quote_ids": 4 },
                { "product": "GLA", "suggested_quote_ids": null },
                { "product": "GLA", "suggested_quote_ids": "" }
              ]
            }
            """);

        Assert.Equal(
            new[] { new BigInteger(1), new BigInteger(2) },
            result.Allocations[0].QuoteIds);
        Assert.Equal(
            new[] { new BigInteger(2), new BigInteger(3) },
            result.Allocations[1].QuoteIds);
        Assert.Equal(new[] { new BigInteger(3) }, result.Allocations[2].QuoteIds);
        Assert.Equal(new[] { new BigInteger(4) }, result.Allocations[3].QuoteIds);
        Assert.Empty(result.Allocations[4].QuoteIds);
        Assert.Empty(result.Allocations[5].QuoteIds);
    }

    [Theory]
    [InlineData("false", "False")]
    [InlineData("0", "0")]
    [InlineData("-1", "-1")]
    [InlineData("\"1.5\"", "'1.5'")]
    public void RejectsInvalidSuggestedQuoteIdsWithTheirValue(string value, string expected)
    {
        var exception = Assert.Throws<TenderImportException>(
            () => ImporterTests.CreateImporter().ImportTenderJson(
                $$"""{"category_tiles":[{"suggested_quote_ids":[{{value}}]}]}"""));

        Assert.Equal(
            $"'category_tiles[1].suggested_quote_ids' must contain quote numbers (1, 2, ...); got {expected}.",
            exception.Message);
    }
}
