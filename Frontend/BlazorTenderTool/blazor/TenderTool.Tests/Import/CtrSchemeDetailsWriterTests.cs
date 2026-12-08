#nullable enable

using TenderTool.Application.Import;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Schemes;

namespace TenderTool.Tests.Import;

public sealed class CtrSchemeDetailsWriterTests
{
    [Fact]
    public void MapsSchemeDetailsAndPreservesTemplateDefaultsForBlankValues()
    {
        var state = CtrExportTestData.CreateState("A");
        var quote = state.ActiveQuote;
        var commencement = new DateOnly(2026, 4, 1);
        quote.SetScheme(new Scheme
        {
            Details = new SchemeDetails
            {
                QuoteNumber = 0,
                SchemeName = "Synthetic Scheme",
                CommencementDate = commencement,
                IsAlexanderForbesScheme = true
            },
            Commission = new CommissionSettings
            {
                InitialCommission = true,
                ScaleCountry = "Test Scale"
            },
            Rating = new RatingSelections { PrimaryIndustry = "Synthetic Industry" }
        });
        quote.SchemeCodes["GLA"] = "GLA-TEST";
        quote.SetAllocated("LSDB", new CategoryId(1000), true);
        quote.SetVariant("LSDB", "accelerator");

        var cells = CtrSchemeDetailsWriter.Write(state, quote);

        Assert.Equal("Scheme Details", Cell(cells, 1, 1)?.TextValue);
        Assert.Equal("Quote Type", Cell(cells, 2, 1)?.TextValue);
        Assert.Equal("GLA-TEST", Cell(cells, 3, 7)?.TextValue);
        Assert.Equal("Synthetic Scheme", Cell(cells, 3, 6)?.TextValue);
        Assert.Equal(1L, Cell(cells, 3, 3)?.IntegerValue);
        Assert.Equal(
            (decimal)(commencement.DayNumber - new DateOnly(1899, 12, 30).DayNumber),
            Cell(cells, 3, 24)?.NumberValue);
        Assert.Equal("Yes", Cell(cells, 3, 31)?.TextValue);
        Assert.Equal("Test Scale", Cell(cells, 3, 32)?.TextValue);
        Assert.Equal("Synthetic Industry", Cell(cells, 3, 49)?.TextValue);
        Assert.Equal("Accelerator", Cell(cells, 3, 67)?.TextValue);
        Assert.False(cells.ContainsKey((3, 2)));
        Assert.Equal("Commission Structre", Cell(cells, 1, 32)?.TextValue);
        Assert.Equal("Jigsaw/TSA Basic Fees", Cell(cells, 4, 1)?.TextValue);
        Assert.Equal("GLA", Cell(cells, 5, 1)?.TextValue);
        Assert.Equal(0m, Cell(cells, 6, 1)?.NumberValue);
    }

    [Fact]
    public void UsesPythonYesNoAndSchemeCodeAndPresenceFallbacks()
    {
        var state = CtrExportTestData.CreateState();
        var quote = state.ActiveQuote;

        Assert.Equal("Yes", CtrSchemeDetailGetters.YesNo(true));
        Assert.Equal("No", CtrSchemeDetailGetters.YesNo(false));
        Assert.Null(CtrSchemeDetailGetters.SchemeDetailValue(7, "Scheme Code -GLA", quote));
        Assert.Null(CtrSchemeDetailGetters.SchemeDetailValue(1, "Unknown", quote));
        Assert.Equal(
            "No",
            CtrSchemeDetailGetters.SchemeDetailValue(66, "GLA", quote)?.TextValue);

        quote.SchemeCodes["GLA"] = "GLA-TEST";
        quote.SetScheme(new Scheme
        {
            Details = new SchemeDetails
            {
                EffectiveDateOfData = null,
                CommencementDate = new DateOnly(2026, 1, 2)
            }
        });
        Assert.Equal(
            "GLA-TEST",
            CtrSchemeDetailGetters.SchemeDetailValue(
                7,
                "Scheme Code -GLA",
                quote)?.TextValue);
        Assert.Equal(
            (decimal)(new DateOnly(2026, 1, 2).DayNumber - new DateOnly(1899, 12, 30).DayNumber),
            CtrSchemeDetailGetters.SchemeDetailValue(
                24,
                "Effective date of Data",
                quote)?.NumberValue);
    }

    private static CtrCellValue? Cell(
        System.Collections.Generic.IReadOnlyDictionary<(int Row, int Column), CtrCellValue?> cells,
        int row,
        int column) =>
        cells.TryGetValue((row, column), out var value) ? value : null;
}
