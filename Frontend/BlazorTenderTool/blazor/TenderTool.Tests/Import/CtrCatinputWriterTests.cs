#nullable enable

using TenderTool.Application.Import;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Import;

public sealed class CtrCatinputWriterTests
{
    [Fact]
    public void WritesHeadersPresenceCategoriesVariantsDetailsAndOrbRows()
    {
        var state = CtrExportTestData.CreateState("A", "B");
        state.RenameCategory(1001, string.Empty);
        var quote = state.ActiveQuote;
        var firstCategory = new CategoryId(1000);
        quote.SetVariant("LSDB", "accelerator");
        quote.SetAllocated("GLA", firstCategory, true);
        quote.SetAllocated("LSDB", firstCategory, true);
        quote.SetAllocated("GIP", firstCategory, true);
        quote.SetAllocated("Extended Family Cover", firstCategory, true);

        var gla = quote.Benefit("GLA", firstCategory)!;
        CtrExportTestData.SetQuoteField(
            gla,
            "cover_type",
            ProductFieldValue.FromText("Flat"));
        CtrExportTestData.SetQuoteField(
            gla,
            "benefit_multiple",
            ProductFieldValue.FromNumber(4m));

        var gip = new GipTipBenefit();
        gip.Initial.Layers[0].Pct = 0.6m;
        gip.Initial.Layers[0].Threshold = 500000m;
        quote.Benefits.SetBenefitDetail("GIP", firstCategory, gip);
        quote.Benefits.SetBenefitDetail(
            "Extended Family Cover",
            firstCategory,
            new ExtFcBenefit
            {
                ParentBands = [new AgeBand { StartAge = 30, EndAge = 64, Cover = 10000m }]
            });

        var cells = CtrCatinputWriter.Write(
            state,
            quote,
            CtrExportTestData.CreateProducts());

        Assert.Equal("Group Life Assurance", CtrExportTestData.Cell(cells, 2, 18)?.TextValue);
        Assert.Equal("A", CtrExportTestData.Cell(cells, 4, 18)?.TextValue);
        Assert.Equal(1000L, CtrExportTestData.Cell(cells, 4, 19)?.IntegerValue);
        Assert.Equal("Yes", CtrExportTestData.Cell(cells, 4, 2)?.TextValue);
        Assert.Equal("Yes", CtrExportTestData.Cell(cells, 4, 3)?.TextValue);
        Assert.Equal("Flat", CtrExportTestData.Cell(cells, 4, 20)?.TextValue);
        Assert.True(cells.ContainsKey((4, 21)));
        Assert.Null(CtrExportTestData.Cell(cells, 4, 21));
        Assert.Equal("A", CtrExportTestData.Cell(cells, 4, 32)?.TextValue);
        Assert.Equal(string.Empty, CtrExportTestData.Cell(cells, 4, 76)?.TextValue);
        Assert.Equal("Multiple", CtrExportTestData.Cell(cells, 4, 78)?.TextValue);
        Assert.Equal(2L, CtrExportTestData.Cell(cells, 4, 79)?.IntegerValue);
        Assert.Equal(0.6m, CtrExportTestData.Cell(cells, 4, 169)?.NumberValue);
        Assert.Equal(
            "30, 64, 10000",
            CtrExportTestData.Cell(cells, 4, 251)?.TextValue);
        Assert.False(cells.ContainsKey((4, 140)));
        Assert.False(cells.ContainsKey((4, 141)));
        Assert.Equal("Category 1001", CtrExportTestData.Cell(cells, 5, 18)?.TextValue);
        Assert.Equal("Category 20", CtrExportTestData.Cell(cells, 23, 18)?.TextValue);
        Assert.Equal(1019L, CtrExportTestData.Cell(cells, 23, 19)?.IntegerValue);
        Assert.Equal(20L, CtrExportTestData.Cell(cells, 46, 1)?.IntegerValue);
        Assert.Equal("None", CtrExportTestData.Cell(cells, 27, 2)?.TextValue);
    }

    [Fact]
    public void WritesRowOneFlagsAndFirstAllocatedFcFamilyUnit()
    {
        var state = CtrExportTestData.CreateState("A", "B");
        var quote = state.ActiveQuote;
        var firstCategory = new CategoryId(1000);
        var secondCategory = new CategoryId(1001);
        quote.PremiumRefund.Enabled = true;
        quote.PremiumRefund.ProLoading = 0.025m;
        quote.PremiumRefund.Applies["GLA"] = true;
        quote.PremiumRefund.Applies["GIP"] = true;
        quote.SetAllocated("FC", firstCategory, true);
        quote.SetAllocated("FC", secondCategory, true);
        quote.SetBenefit(
            "FC",
            firstCategory,
            new FcCategory { FamilyUnit = "Member & Spouse" });
        quote.SetBenefit(
            "FC",
            secondCategory,
            new FcCategory { FamilyUnit = "Later category" });
        quote.Members.SetSheetRows(
            "Member Data - GLA",
            [new MemberRow { Name = "A" }]);
        quote.Members.SetSheetRows("Member Data - SP", [new MemberRow()]);

        var cells = CtrCatinputWriter.Write(
            state,
            quote,
            CtrExportTestData.CreateProducts());

        Assert.Equal(2L, CtrExportTestData.Cell(cells, 1, 8)?.IntegerValue);
        Assert.Equal("Yes", CtrExportTestData.Cell(cells, 1, 12)?.TextValue);
        Assert.Equal("Yes", CtrExportTestData.Cell(cells, 1, 20)?.TextValue);
        Assert.Equal(0.025m, CtrExportTestData.Cell(cells, 1, 21)?.NumberValue);
        Assert.Equal("Yes", CtrExportTestData.Cell(cells, 1, 22)?.TextValue);
        Assert.Equal("No", CtrExportTestData.Cell(cells, 1, 23)?.TextValue);
        Assert.Equal("Yes", CtrExportTestData.Cell(cells, 1, 25)?.TextValue);
        Assert.Equal("No", CtrExportTestData.Cell(cells, 1, 62)?.TextValue);
        Assert.Equal("Member & Spouse", CtrExportTestData.Cell(cells, 1, 148)?.TextValue);
    }

    [Fact]
    public void FamilyCoverParentsAmountIsDistinctFromExtendedFamilyParentBands()
    {
        var state = CtrExportTestData.CreateState("A", "B");
        var quote = state.ActiveQuote;
        var category = new CategoryId(1000);
        quote.SetAllocated("FC", category, true);
        quote.SetAllocated("Extended Family Cover", category, true);
        quote.SetBenefit("FC", category, new FcCategory { ParentsCover = 7000m });
        quote.Benefits.SetBenefitDetail(
            "Extended Family Cover",
            category,
            new ExtFcBenefit
            {
                ParentBands = [new AgeBand { StartAge = 30, EndAge = 64, Cover = 10000m }]
            });

        var cells = CtrCatinputWriter.Write(
            state,
            quote,
            CtrExportTestData.CreateProducts());
        var row = CtrCatinputLayout.CatRow0 + 1;

        Assert.Equal(7000m, CtrExportTestData.Cell(cells, row, 154)?.NumberValue);
        Assert.Equal("Yes", CtrExportTestData.Cell(cells, row, 246)?.TextValue);
        Assert.Equal("30, 64, 10000", CtrExportTestData.Cell(cells, row, 251)?.TextValue);
    }
}
