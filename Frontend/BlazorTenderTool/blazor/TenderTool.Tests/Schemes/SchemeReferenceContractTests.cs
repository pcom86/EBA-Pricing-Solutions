#nullable enable

using TenderTool.Application.Schemes;

namespace TenderTool.Tests.Schemes;

public sealed class SchemeReferenceContractTests
{
    [Fact]
    public void ReferenceOptionIncludesConcurrencyAndLifecycleData()
    {
        var option = new ReferenceOption(
            Guid.NewGuid(),
            SchemeReferenceList.PrimaryIndustry,
            "Manufacturing & Repairs",
            10,
            true,
            "version-1");

        Assert.True(option.IsActive);
        Assert.Equal("version-1", option.ConcurrencyToken);
        Assert.Equal(
            SchemeReferenceList.PrimaryIndustry,
            option.List);
    }

    [Fact]
    public void CommissionBandUsesDecimalRateAndNullableThreshold()
    {
        var band = new CommissionBand(
            Guid.NewGuid(),
            "South Africa",
            "Broker",
            1,
            0.075m,
            200000m,
            true,
            "version-1");

        Assert.Equal(0.075m, band.Rate);
        Assert.Equal(200000m, band.Threshold);
    }

    [Fact]
    public void WriteCommandsRequireExpectedConcurrencyToken()
    {
        var command = new UpdateReferenceOptionCommand(
            Guid.NewGuid(),
            "Updated value",
            2,
            true,
            "expected-version",
            "Correcting master data");

        Assert.Equal(
            "expected-version",
            command.ExpectedConcurrencyToken);

        Assert.False(
            string.IsNullOrWhiteSpace(
                command.ChangeReason));
    }

    [Fact]
    public void ListEnumCategorisesListsWithoutHardCodingValues()
    {
        var values = Enum.GetValues<SchemeReferenceList>();

        Assert.Contains(
            SchemeReferenceList.QuoteType,
            values);

        Assert.Contains(
            SchemeReferenceList.PrimaryIndustry,
            values);

        Assert.DoesNotContain(
            values,
            value => value.ToString() ==
                "Manufacturing");
    }
}
