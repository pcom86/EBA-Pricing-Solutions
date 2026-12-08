#nullable enable

using TenderTool.Domain.Schemes;

namespace TenderTool.Tests.Schemes;

public sealed class SchemeTests
{
    [Fact]
    public void DefaultsMatchPythonSchemeInputsDefaults()
    {
        var scheme = new Scheme();

        Assert.Equal("New Business", scheme.Details.QuoteType);
        Assert.Equal(1, scheme.Details.QuoteNumber);
        Assert.Equal("Broker", scheme.Details.Intermediary);
        Assert.Equal("South Africa", scheme.Commission.ScaleCountry);
        Assert.Equal(1.0m, scheme.Commission.PercentageApplied);
        Assert.Equal("Monthly", scheme.Fees.PremiumFrequency);
        Assert.Equal("Standard", scheme.Fees.Structure);
        Assert.Equal("Pensionable", scheme.Rating.SalaryDefinition);
    }

    [Fact]
    public void CopyCreatesIndependentNestedRecords()
    {
        var source = new Scheme
        {
            Details = new SchemeDetails
            {
                SchemeName = "Source",
            },
        };

        var copy = source.Copy();

        Assert.NotSame(source, copy);
        Assert.NotSame(source.Details, copy.Details);
        Assert.NotSame(source.Commission, copy.Commission);
        Assert.NotSame(source.Fees, copy.Fees);
        Assert.NotSame(source.Rating, copy.Rating);
        Assert.Equal("Source", copy.Details.SchemeName);
    }
}
