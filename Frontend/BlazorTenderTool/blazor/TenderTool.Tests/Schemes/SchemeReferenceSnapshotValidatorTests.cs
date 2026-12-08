#nullable enable

using TenderTool.Application.Schemes;
using TenderTool.Application.Schemes.Import;

namespace TenderTool.Tests.Schemes;

public sealed class SchemeReferenceSnapshotValidatorTests
{
    [Fact]
    public void AcceptsValidSnapshotAndUsesSourceOrderAsDisplayOrder()
    {
        var result = SchemeReferenceSnapshotValidator.Validate(
            SchemeReferenceSnapshotFixture.CreateValidSnapshot());

        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
        var quoteTypes = result.Snapshot!.Options
            .Where(option => option.List == SchemeReferenceList.QuoteType)
            .OrderBy(option => option.DisplayOrder)
            .Select(option => option.Value)
            .ToArray();
        Assert.Equal(new[] { "New Business", "Review" }, quoteTypes);
    }

    [Fact]
    public void TrimsSurroundingWhitespaceFromDoerCheckerNames()
    {
        var valid = SchemeReferenceSnapshotFixture.CreateValidSnapshot();
        var snapshot = valid with
        {
            DoerCheckerAssignments =
            [
                valid.DoerCheckerAssignments[0] with { Name = "  Padded Name  " },
                valid.DoerCheckerAssignments[1],
            ],
        };

        var result = SchemeReferenceSnapshotValidator.Validate(snapshot);

        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
        Assert.Contains(result.Snapshot!.DoerCheckerAssignments, assignment => assignment.Name == "Padded Name");
    }

    [Theory]
    [InlineData("unknown source type")]
    [InlineData("empty option list")]
    [InlineData("duplicate option after normalization")]
    [InlineData("quote number zero")]
    [InlineData("quote number above maximum")]
    [InlineData("quote number with leading zero")]
    [InlineData("non numeric quote number")]
    [InlineData("unknown doer checker role")]
    [InlineData("doer quote type not in quote types")]
    [InlineData("duplicate doer checker assignment")]
    [InlineData("orphaned secondary industry")]
    [InlineData("duplicate secondary industry")]
    [InlineData("negative commission rate")]
    [InlineData("commission rate above one")]
    [InlineData("commission rate with too many decimal places")]
    [InlineData("negative threshold")]
    [InlineData("threshold with too many decimal places")]
    [InlineData("band number zero")]
    [InlineData("band number above maximum")]
    [InlineData("duplicate commission band")]
    [InlineData("no commission with a named intermediary")]
    [InlineData("unknown commission scale")]
    public void RejectsInvalidSnapshot(string scenario)
    {
        var snapshot = Mutate(SchemeReferenceSnapshotFixture.CreateValidSnapshot(), scenario);

        var result = SchemeReferenceSnapshotValidator.Validate(snapshot);

        Assert.False(result.IsValid);
        Assert.NotEmpty(result.Errors);
        Assert.Null(result.Snapshot);
    }

    private static SchemeReferenceSnapshot Mutate(
        SchemeReferenceSnapshot valid,
        string scenario)
    {
        var options = valid.Options;
        var doerCheckers = valid.DoerCheckerAssignments;
        var secondaryIndustries = valid.SecondaryIndustries;
        var bands = valid.CommissionBands;

        return scenario switch
        {
            "unknown source type" => valid with
            {
                Source = valid.Source with { Type = "Manual" },
            },
            "empty option list" => valid with
            {
                Options = options with { QuoteType = [] },
            },
            "duplicate option after normalization" => valid with
            {
                Options = options with { Region = ["Region A", "REGION A"] },
            },
            "quote number zero" => valid with
            {
                Options = options with { QuoteNumber = ["0"] },
            },
            "quote number above maximum" => valid with
            {
                Options = options with { QuoteNumber = ["7"] },
            },
            "quote number with leading zero" => valid with
            {
                Options = options with { QuoteNumber = ["01"] },
            },
            "non numeric quote number" => valid with
            {
                Options = options with { QuoteNumber = ["abc"] },
            },
            "unknown doer checker role" => valid with
            {
                DoerCheckerAssignments =
                [
                    doerCheckers[0] with { Role = "Owner" },
                    doerCheckers[1],
                ],
            },
            "doer quote type not in quote types" => valid with
            {
                DoerCheckerAssignments =
                [
                    doerCheckers[0] with { QuoteType = "Unknown" },
                    doerCheckers[1],
                ],
            },
            "duplicate doer checker assignment" => valid with
            {
                DoerCheckerAssignments =
                [
                    doerCheckers[0],
                    doerCheckers[0],
                    doerCheckers[1],
                ],
            },
            "orphaned secondary industry" => valid with
            {
                SecondaryIndustries =
                [
                    secondaryIndustries[0] with { PrimaryIndustry = "Missing" },
                ],
            },
            "duplicate secondary industry" => valid with
            {
                SecondaryIndustries =
                [
                    secondaryIndustries[0],
                    secondaryIndustries[0],
                ],
            },
            "negative commission rate" => valid with
            {
                CommissionBands =
                [
                    bands[0] with { Rate = -0.01m },
                    bands[1],
                    bands[2],
                ],
            },
            "commission rate above one" => valid with
            {
                CommissionBands =
                [
                    bands[0] with { Rate = 1.01m },
                    bands[1],
                    bands[2],
                ],
            },
            "commission rate with too many decimal places" => valid with
            {
                CommissionBands =
                [
                    bands[0] with { Rate = 0.123456789m },
                    bands[1],
                    bands[2],
                ],
            },
            "negative threshold" => valid with
            {
                CommissionBands =
                [
                    bands[0] with { Threshold = -1m },
                    bands[1],
                    bands[2],
                ],
            },
            "threshold with too many decimal places" => valid with
            {
                CommissionBands =
                [
                    bands[0] with { Threshold = 1.001m },
                    bands[1],
                    bands[2],
                ],
            },
            "band number zero" => valid with
            {
                CommissionBands =
                [
                    bands[0] with { BandNumber = 0 },
                    bands[1],
                    bands[2],
                ],
            },
            "band number above maximum" => valid with
            {
                CommissionBands =
                [
                    bands[0] with { BandNumber = 101 },
                    bands[1],
                    bands[2],
                ],
            },
            "duplicate commission band" => valid with
            {
                CommissionBands =
                [
                    bands[0],
                    bands[0],
                    bands[1],
                    bands[2],
                ],
            },
            "no commission with a named intermediary" => valid with
            {
                CommissionBands =
                [
                    bands[0],
                    bands[1],
                    bands[2] with { Intermediary = "Broker" },
                ],
            },
            "unknown commission scale" => valid with
            {
                CommissionBands =
                [
                    bands[0] with { CommissionScale = "Atlantis" },
                    bands[1],
                    bands[2],
                ],
            },
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null),
        };
    }
}
