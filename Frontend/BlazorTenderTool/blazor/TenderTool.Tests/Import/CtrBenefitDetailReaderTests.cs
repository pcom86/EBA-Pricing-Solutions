#nullable enable

using TenderTool.Application.Import;
using TenderTool.Domain.Benefits;

namespace TenderTool.Tests.Import;

public sealed class CtrBenefitDetailReaderTests
{
    [Fact]
    public void ReadsGipPathsAndDefaultsMissingValues()
    {
        var benefit = new GipTipBenefit();
        benefit.Initial.Layers[0].Pct = 0.6m;

        var pct = CtrBenefitDetailReader.BdGet(
            benefit,
            "initial.layers[0].pct");
        var missingLayer = CtrBenefitDetailReader.BdGet(
            benefit,
            "initial.layers[8].pct");
        var missingValue = CtrBenefitDetailReader.BdValue(
            benefit,
            "initial.layers[8].pct");

        Assert.Equal(0.6m, pct?.NumberValue);
        Assert.Null(missingLayer);
        Assert.Equal(0L, missingValue.IntegerValue);
        Assert.Equal("No", CtrBenefitDetailReader.BdGet(benefit, "hcc.include")?.TextValue);
    }

    [Fact]
    public void SerializesAgeBandsWithPythonCtrNumberFormatting()
    {
        var benefit = new ExtFcBenefit
        {
            ParentBands =
            [
                new AgeBand { StartAge = 30, EndAge = 64, Cover = 10000m },
                new AgeBand { StartAge = 65, EndAge = 74, Cover = 15000.5m }
            ]
        };

        Assert.Equal("10000", CtrBenefitDetailReader.NumText(10000m));
        Assert.Equal(
            "30, 64, 10000; 65, 74, 15000.5",
            CtrBenefitDetailReader.BdGet(benefit, "@parent_bands")?.TextValue);
    }

    [Fact]
    public void KeepsMissingBandValueEmptyAndMapsTopLevelValues()
    {
        var benefit = new ExtFcBenefit
        {
            ParentBands = null!,
            ExtParentsSelected = "Yes"
        };

        Assert.Equal(
            string.Empty,
            CtrBenefitDetailReader.BdValue(benefit, "@parent_bands").TextValue);
        Assert.Equal(
            "Yes",
            CtrBenefitDetailReader.BdGet(benefit, "ext_parents_selected")?.TextValue);
        Assert.Equal(
            "30, 64, 10000; 65, 74, 10000; 75, 100, 10000",
            CtrBenefitDetailReader.BandsToText(new ExtFcBenefit().ParentBands));
    }
}
