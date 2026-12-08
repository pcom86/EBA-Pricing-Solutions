#nullable enable

using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Rules;

public sealed class AgeBandIntegrationTests
{
    [Fact]
    public void ExtendedFamilyDefaultsProduceNoIssues()
    {
        var issues = AgeBandIntegration.ValidateExtFcBands(
            "Extended Family Cover",
            new ExtFcBenefit(),
            1000);

        Assert.Empty(issues);
    }

    [Fact]
    public void ExtendedFamilyMapsParentAndFamilyIssuesInSourceOrder()
    {
        var detail = new ExtFcBenefit
        {
            ExtOtherFamSelected = "Yes",
            ParentBands =
            [
                new() { StartAge = 30, EndAge = 64, Cover = 10000 },
                new() { StartAge = 64, EndAge = 74, Cover = 15000 }
            ],
            FamilyBands =
            [
                new() { StartAge = 20, EndAge = 10, Cover = 10000 }
            ]
        };

        var issues = AgeBandIntegration.ValidateExtFcBands(
            "Extended Family Cover",
            detail,
            1000);

        Assert.Equal(2, issues.Count);
        Assert.Equal(
            new Issue(
                "Extended Family Cover",
                "parent_bands.1.start_age",
                1000,
                "Band 2 overlaps Band 1. Age ranges are inclusive."),
            issues[0]);
        Assert.Equal(
            new Issue(
                "Extended Family Cover",
                "family_bands.0.start_age",
                1000,
                "Band 1 start age must not exceed its end age."),
            issues[1]);
        Assert.Contains(new ValidationTarget("Extended Family Cover", "parent_bands.1.start_age", "1000"), issues[0].Targets);
        Assert.Contains(new ValidationTarget("Extended Family Cover", "parent_bands.1.end_age", "1000"), issues[0].Targets);
        Assert.Equal(0, issues[0].RelatedRow);
    }

    [Fact]
    public void ExtendedFamilyReportsPartialRowsAndAllowsGaps()
    {
        var partial = new ExtFcBenefit
        {
            ExtOtherFamSelected = "Yes",
            ParentBands = [],
            FamilyBands =
            [
                new() { StartAge = 30, Cover = 10000 }
            ]
        };

        var partialIssue = Assert.Single(AgeBandIntegration.ValidateExtFcBands(
            "Extended Family Cover",
            partial,
            1000));
        Assert.Equal("family_bands.0.end_age", partialIssue.Field);
        Assert.Equal("Band 1 requires an end age.", partialIssue.Message);
        Assert.Equal(new ValidationTarget("Extended Family Cover", "family_bands.0.end_age", "1000"),
            Assert.Single(partialIssue.Targets));

        var gap = new ExtFcBenefit
        {
            ExtOtherFamSelected = "Yes",
            ParentBands = [],
            FamilyBands =
            [
                new() { StartAge = 0, EndAge = 5, Cover = 10000 },
                new() { StartAge = 7, EndAge = 10, Cover = 20000 }
            ]
        };
        Assert.Empty(AgeBandIntegration.ValidateExtFcBands(
            "Extended Family Cover",
            gap,
            1000));
    }

    [Fact]
    public void UnselectedExtendedFamilyBandsAreRetainedButNotValidated()
    {
        var detail = new ExtFcBenefit
        {
            ExtParentsSelected = "No",
            ExtOtherFamSelected = "No",
            ParentBands = [new() { StartAge = 80, EndAge = 70, Cover = 100m }],
            FamilyBands = [new() { StartAge = 50, EndAge = 40, Cover = 100m }]
        };
        Assert.Empty(AgeBandIntegration.ValidateExtFcBands("Extended Family Cover", detail, 1000));
        Assert.Equal(80, detail.ParentBands[0].StartAge);
        detail.ExtParentsSelected = "Yes";
        var issue = Assert.Single(AgeBandIntegration.ValidateExtFcBands("Extended Family Cover", detail, 1000));
        Assert.StartsWith("parent_bands", issue.Field);
        detail.ExtOtherFamSelected = "Yes";
        Assert.Equal(2, AgeBandIntegration.ValidateExtFcBands("Extended Family Cover", detail, 1000).Count);
    }

    [Fact]
    public void OrbThresholdsAllowFractionalValuesAndMapDuplicateFields()
    {
        var valid = new OrbProductDetail
        {
            AgeBands =
            [
                new() { StartAge = 15.5m },
                new() { StartAge = 20.25m },
                new() { StartAge = 30m }
            ]
        };
        Assert.Empty(AgeBandIntegration.ValidateOrbAgeBands("GLA", valid, 1000));

        var duplicate = new OrbProductDetail
        {
            AgeBands =
            [
                new() { StartAge = 15m },
                new() { StartAge = 15m },
                new() { StartAge = 30m }
            ]
        };
        var issue = Assert.Single(
            AgeBandIntegration.ValidateOrbAgeBands("GLA", duplicate, 1000));

        Assert.Equal("age_bands.1.start_age", issue.Field);
        Assert.Equal(1000, issue.Index);
        Assert.Equal("GLA", issue.Area);
        Assert.Equal("error", issue.Severity);
        Assert.Equal(new ValidationTarget("GLA", "age_bands.1.start_age", "1000"), Assert.Single(issue.Targets));
        Assert.Equal(0, issue.RelatedRow);
        Assert.Equal(
            "Band 2 threshold must be greater than Band 1 threshold (15).",
            issue.Message);
    }

    [Fact]
    public void OrbThresholdsReportInternalBlankRows()
    {
        var detail = new OrbProductDetail
        {
            AgeBands =
            [
                new() { StartAge = 15m },
                new(),
                new() { StartAge = 30m }
            ]
        };

        var issue = Assert.Single(
            AgeBandIntegration.ValidateOrbAgeBands("GLA", detail, 1000));
        Assert.Equal("age_bands.1.start_age", issue.Field);
        Assert.Equal(
            "Band 2 is blank between populated thresholds. Remove it or complete it.",
            issue.Message);
    }

    [Fact]
    public void RichValidationHandlesNullUnknownAndKnownDetails()
    {
        Assert.Empty(AgeBandIntegration.ValidateRichAgeBands("GLA", null, 1000));
        Assert.Empty(AgeBandIntegration.ValidateRichAgeBands(
            "Other",
            new UnsupportedBenefit(),
            1000));

        var orb = new OrbProductDetail
        {
            AgeBands = [new() { StartAge = 15m }, new() { StartAge = 15m }]
        };
        var issue = Assert.Single(
            AgeBandIntegration.ValidateRichAgeBands("GLA", orb, 1000));
        Assert.Equal("age_bands.1.start_age", issue.Field);

        var extFc = new ExtFcBenefit
        {
            ParentBands =
            [
                new() { StartAge = 30, EndAge = 64, Cover = 10000 },
                new() { StartAge = 64, EndAge = 74, Cover = 15000 }
            ]
        };
        issue = Assert.Single(
            AgeBandIntegration.ValidateRichAgeBands("Extended Family Cover", extFc, 1000));
        Assert.Equal("parent_bands.1.start_age", issue.Field);
    }

    [Fact]
    public void NullBandCollectionsAreSkipped()
    {
        var extFc = new ExtFcBenefit
        {
            ParentBands = null!,
            FamilyBands = null!
        };
        var orb = new OrbProductDetail { AgeBands = null! };

        Assert.Empty(AgeBandIntegration.ValidateExtFcBands(
            "Extended Family Cover",
            extFc,
            1000));
        Assert.Empty(AgeBandIntegration.ValidateOrbAgeBands("GLA", orb, 1000));
    }

    private sealed class UnsupportedBenefit : IBenefitValue
    {
        public IBenefitValue Copy() => new UnsupportedBenefit();
    }
}
