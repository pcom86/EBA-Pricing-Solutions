#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Rules;

public sealed class AgeBandValidationTests
{
    [Fact]
    public void EmptyAndNullInputsRespectRequiredFlags()
    {
        Assert.Empty(AgeBandValidation.ValidateInclusiveRanges(null));
        Assert.Empty(AgeBandValidation.ValidateIncreasingThresholds(null));

        var rangeIssue = Assert.Single(
            AgeBandValidation.ValidateInclusiveRanges(
                [],
                requireAtLeastOne: true));
        Assert.Equal(-1, rangeIssue.Row);
        Assert.Empty(rangeIssue.Fields);
        Assert.Equal("Add at least one age band.", rangeIssue.Message);

        var thresholdIssue = Assert.Single(
            AgeBandValidation.ValidateIncreasingThresholds(
                [],
                requireAtLeastOne: true));
        Assert.Equal(-1, thresholdIssue.Row);
        Assert.Empty(thresholdIssue.Fields);
        Assert.Equal(
            "Add at least one age-band threshold.",
            thresholdIssue.Message);
    }

    [Fact]
    public void InclusiveRangesAcceptContiguousBandsAndOptionalGaps()
    {
        var contiguous = AgeBandValidation.ValidateInclusiveRanges(
        [
            new(0, 15, 1000),
            new(16, 20, 2000)
        ],
        valueAttrs: ["cover"]);
        var gap = AgeBandValidation.ValidateInclusiveRanges(
        [
            new(0, 15, 1000),
            new(17, 20, 2000)
        ],
        valueAttrs: ["cover"]);

        Assert.Empty(contiguous);
        Assert.Empty(gap);
    }

    [Fact]
    public void InclusiveRangesReportOverlapAndOrderingWithExactRows()
    {
        var issues = AgeBandValidation.ValidateInclusiveRanges(
        [
            new(0, 15, 1000),
            new(15, 20, 2000)
        ],
        valueAttrs: ["cover"]);

        var issue = Assert.Single(issues);
        Assert.Equal(1, issue.Row);
        Assert.Equal(0, issue.OtherRow);
        Assert.Equal(["start_age", "end_age"], issue.Fields);
        Assert.Equal(
            "Band 2 overlaps Band 1. Age ranges are inclusive.",
            issue.Message);
    }

    [Fact]
    public void RangeIssuesPreservePerRowMessageAndFieldOrder()
    {
        var issues = AgeBandValidation.ValidateInclusiveRanges(
        [
            new("abc", -1, null)
        ],
        valueAttrs: ["cover"]);

        Assert.Equal(
            [
                "Band 1 start age must be numeric.",
                "Band 1 requires cover.",
                "Band 1 end age cannot be negative."
            ],
            issues.Select(issue => issue.Message));
        Assert.Equal(
            ["start_age", "cover", "end_age"],
            issues.Select(issue => issue.Fields.Single()));
    }

    [Fact]
    public void BlankRowsBeforePopulatedRowsAreReportedFirst()
    {
        var issues = AgeBandValidation.ValidateInclusiveRanges(
        [
            new(0, 15, 1000),
            null,
            new(16, 20, 2000)
        ],
        valueAttrs: ["cover"]);

        var issue = Assert.Single(issues);
        Assert.Equal(1, issue.Row);
        Assert.Equal(["start_age", "end_age"], issue.Fields);
        Assert.Equal(
            "Band 2 is blank between populated bands. Remove it or complete it.",
            issue.Message);
    }

    [Fact]
    public void DisallowedGapsAndFractionalAgeRulesMatchOptions()
    {
        var gap = Assert.Single(AgeBandValidation.ValidateInclusiveRanges(
        [
            new(0, 15, 1000),
            new(17, 20, 2000)
        ],
        valueAttrs: ["cover"],
        allowGaps: false));
        Assert.Equal(
            "Band 2 must start at age 16 to follow Band 1 without a gap.",
            gap.Message);

        var fractionalGap = Assert.Single(
            AgeBandValidation.ValidateInclusiveRanges(
            [
                new(0, 15.5, 1000),
                new(17, 20, 2000)
            ],
            valueAttrs: ["cover"],
            requireWholeAges: false,
            allowGaps: false));
        Assert.Equal(
            "Band 2 must start at age 16.5 to follow Band 1 without a gap.",
            fractionalGap.Message);

        var wholeAgeIssues = AgeBandValidation.ValidateInclusiveRanges(
        [new(0.5, 15.5, 1000)],
        valueAttrs: ["cover"]);
        Assert.Equal(
            ["Band 1 start age must be a whole number.",
             "Band 1 end age must be a whole number."],
            wholeAgeIssues.Select(issue => issue.Message));
    }

    [Fact]
    public void FractionalRangeGapMessagePreservesPythonFloatPrecision()
    {
        var issue = Assert.Single(AgeBandValidation.ValidateInclusiveRanges(
        [
            new(0, 15.1234567, 1000),
            new(17, 20, 2000)
        ],
        valueAttrs: ["cover"],
        requireWholeAges: false,
        allowGaps: false));

        Assert.Equal(
            "Band 2 must start at age 16.1234567 to follow Band 1 without a gap.",
            issue.Message);
    }

    [Fact]
    public void MissingRangeValuesUseExactRequiredMessages()
    {
        var missingStart = Assert.Single(
            AgeBandValidation.ValidateInclusiveRanges(
            [new(null, 15, 1000)],
            valueAttrs: ["cover"]));
        var missingEnd = Assert.Single(
            AgeBandValidation.ValidateInclusiveRanges(
            [new(0, null, 1000)],
            valueAttrs: ["cover"]));
        var missingCover = Assert.Single(
            AgeBandValidation.ValidateInclusiveRanges(
            [new(0, 15, null)],
            valueAttrs: ["cover"]));

        Assert.Equal("Band 1 requires a start age.", missingStart.Message);
        Assert.Equal("Band 1 requires an end age.", missingEnd.Message);
        Assert.Equal("Band 1 requires cover.", missingCover.Message);
    }

    [Fact]
    public void ValueOnlyRangeRowRequiresStartAndEndAges()
    {
        var issues = AgeBandValidation.ValidateInclusiveRanges(
        [new(null, null, 1000)],
        valueAttrs: ["cover"]);

        Assert.Equal(
            [
                "Band 1 requires a start age.",
                "Band 1 requires an end age."
            ],
            issues.Select(issue => issue.Message));
        Assert.Equal(["start_age", "end_age"], issues.Select(issue => issue.Fields.Single()));
    }

    [Fact]
    public void PythonAsciiSeparatorWhitespaceCountsAsBlank()
    {
        var issue = Assert.Single(AgeBandValidation.ValidateInclusiveRanges(
        [new("\u001c", 1)]));
        var surroundingWhitespace = AgeBandValidation.ValidateInclusiveRanges(
        [new("\u001c0\u001c", 1)]);

        Assert.Equal("Band 1 requires a start age.", issue.Message);
        Assert.Empty(surroundingWhitespace);
    }

    [Fact]
    public void InvalidRowsDoNotParticipateInOverlapChecks()
    {
        var issues = AgeBandValidation.ValidateInclusiveRanges(
        [
            new(0, 15, 1000),
            new(10, 20, null),
            new(16, 30, 1000)
        ],
        valueAttrs: ["cover"]);

        Assert.Equal(
            ["Band 2 requires cover."],
            issues.Select(issue => issue.Message));
    }

    [Fact]
    public void CustomCalculatorAttributesAndPythonDictionaryFixturesUseTypedRows()
    {
        var issues = AgeBandValidation.ValidateInclusiveRanges(
        [
            new(MinAge: 0, MaxAge: 40),
            new(MinAge: 41, MaxAge: 65)
        ],
        startAttr: "min_age",
        endAttr: "max_age",
        requireAtLeastOne: true,
        requireWholeAges: true);

        Assert.Empty(issues);

        var dictionaryFixtureEquivalent =
            AgeBandValidation.ValidateInclusiveRanges(
            [
                new(0, 15, 1000),
                new(16, 20, 2000)
            ],
            valueAttrs: ["cover"]);
        Assert.Empty(dictionaryFixtureEquivalent);
    }

    [Fact]
    public void TypedDictionaryRowsPreservePythonDictionaryLookupBehavior()
    {
        var ranges = AgeBandValidation.ValidateInclusiveRanges(
        [
            AgeBandRange.FromFields(new Dictionary<string, AgeBandInputValue>
            {
                ["start_age"] = 0,
                ["end_age"] = 15,
                ["cover"] = 1000
            }),
            AgeBandRange.FromFields(new Dictionary<string, AgeBandInputValue>
            {
                ["start_age"] = 16,
                ["end_age"] = 20,
                ["cover"] = 2000
            })
        ],
        valueAttrs: ["cover"]);
        var thresholds = AgeBandValidation.ValidateIncreasingThresholds(
        [
            new Dictionary<string, AgeBandInputValue>
            {
                ["start_age"] = 20
            },
            new Dictionary<string, AgeBandInputValue>
            {
                ["start_age"] = 10
            }
        ]);

        Assert.Empty(ranges);
        Assert.Equal(
            "Band 2 threshold must be greater than Band 1 threshold (20).",
            Assert.Single(thresholds).Message);
    }

    [Fact]
    public void TypedRangeRowsPreserveCustomValueAttributeLookup()
    {
        var range = AgeBandRange.FromFields(new Dictionary<string, AgeBandInputValue>
        {
            ["start_age"] = 0,
            ["end_age"] = 15,
            ["custom"] = 1
        });

        Assert.Empty(AgeBandValidation.ValidateInclusiveRanges(
            [range],
            valueAttrs: ["custom"]));
    }

    [Fact]
    public void RangeMatrixCoversParsingBoundsOrderingAndBlankRows()
    {
        Assert.Empty(AgeBandValidation.ValidateInclusiveRanges(
        [
            new(" 0 ", "15", "1000.0", "1"),
            new("16", " 20", "2000", "1"),
            new()
        ],
        valueAttrs: ["cover", "benefit_pct"]));

        var malformed = AgeBandValidation.ValidateInclusiveRanges(
        [new("abc", "x1", "lots", "n/a")],
        valueAttrs: ["cover", "benefit_pct"]);
        Assert.Equal(
            [
                "Band 1 start age must be numeric.",
                "Band 1 end age must be numeric.",
                "Band 1 cover must be numeric.",
                "Band 1 benefit pct must be numeric."
            ],
            malformed.Select(issue => issue.Message));

        var invalidValues = AgeBandValidation.ValidateInclusiveRanges(
        [new(true, false, true)],
        valueAttrs: ["cover"]);
        Assert.Equal(3, invalidValues.Count);
        Assert.All(
            invalidValues,
            issue => Assert.Contains("must be numeric", issue.Message));

        var negativeAndReversed = AgeBandValidation.ValidateInclusiveRanges(
        [new(-1, -2, -3)],
        valueAttrs: ["cover"]);
        Assert.Equal(
            [
                "Band 1 cover cannot be negative.",
                "Band 1 start age cannot be negative.",
                "Band 1 end age cannot be negative.",
                "Band 1 start age must not exceed its end age."
            ],
            negativeAndReversed.Select(issue => issue.Message));

        var outOfOrder = Assert.Single(
            AgeBandValidation.ValidateInclusiveRanges(
            [
                new(30, 40, 1),
                new(0, 10, 1)
            ],
            valueAttrs: ["cover"]));
        Assert.Equal(
            "Band 2 must start after Band 1.",
            outOfOrder.Message);

        var leadingBlank = Assert.Single(
            AgeBandValidation.ValidateInclusiveRanges(
            [
                new(),
                new(0, 10, 1)
            ],
            valueAttrs: ["cover"]));
        Assert.Equal(0, leadingBlank.Row);
        Assert.Contains("blank between populated bands", leadingBlank.Message);
    }

    [Fact]
    public void EverythingRangeMatrixCasePreservesIssueAndOverlapOrder()
    {
        var issues = AgeBandValidation.ValidateInclusiveRanges(
        [
            new(),
            new("x", -3, -1, null),
            new(5, 4, 1, 1),
            new(0, 15.5, 1, 1),
            new(10, 20, 1, 1),
            new(1, 2, 1, 1)
        ]);

        Assert.Equal(
            [
                "Band 1 is blank between populated bands. Remove it or complete it.",
                "Band 2 start age must be numeric.",
                "Band 2 end age cannot be negative.",
                "Band 3 start age must not exceed its end age.",
                "Band 4 end age must be a whole number.",
                "Band 6 must start after Band 5."
            ],
            issues.Select(issue => issue.Message));
    }

    [Fact]
    public void PythonNumericUnderscoresAreAcceptedOnlyBetweenDigits()
    {
        var validRange = AgeBandValidation.ValidateInclusiveRanges(
        [new("1_0", "15", 1000)],
        valueAttrs: ["cover"]);
        var invalidRange = AgeBandValidation.ValidateInclusiveRanges(
        [new("1__0", "15", 1000)],
        valueAttrs: ["cover"]);
        var validThreshold = AgeBandValidation.ValidateIncreasingThresholds(
        [new AgeBandThreshold("1_5")]);
        var invalidThreshold = AgeBandValidation.ValidateIncreasingThresholds(
        [new AgeBandThreshold("1__5")]);

        Assert.Empty(validRange);
        Assert.Equal(
            "Band 1 start age must be numeric.",
            Assert.Single(invalidRange).Message);
        Assert.Empty(validThreshold);
        Assert.Equal(
            "Band 1 threshold must be numeric.",
            Assert.Single(invalidThreshold).Message);
    }

    [Fact]
    public void PairwiseOverlapsAndThresholdsSkipInvalidRowsAsPythonDoes()
    {
        var overlaps = AgeBandValidation.ValidateInclusiveRanges(
        [
            new(0, 30, 1),
            new(10, 40, 1),
            new(20, 50, 1)
        ],
        valueAttrs: ["cover"]);
        Assert.Equal(
            [
                (1, 0, "Band 2 overlaps Band 1. Age ranges are inclusive."),
                (2, 0, "Band 3 overlaps Band 1. Age ranges are inclusive."),
                (2, 1, "Band 3 overlaps Band 2. Age ranges are inclusive.")
            ],
            overlaps.Select(issue =>
                (issue.Row, issue.OtherRow, issue.Message)));

        var thresholds = AgeBandValidation.ValidateIncreasingThresholds(
        [
            new AgeBandThreshold(20),
            new AgeBandThreshold(10)
        ],
        requireWholeAges: true);
        Assert.Equal(
            "Band 2 threshold must be greater than Band 1 threshold (20).",
            Assert.Single(thresholds).Message);
    }

    [Fact]
    public void ThresholdsAcceptIncreasingAndBareNumericValues()
    {
        var issues = AgeBandValidation.ValidateIncreasingThresholds(
        [
            new AgeBandThreshold(15),
            new AgeBandThreshold("20"),
            30.0,
            ""
        ]);

        Assert.Empty(issues);
    }

    [Fact]
    public void DuplicateThresholdReportsExactMessageAndPreviousRow()
    {
        var issues = AgeBandValidation.ValidateIncreasingThresholds(
        [
            new AgeBandThreshold(15),
            new AgeBandThreshold(15),
            new AgeBandThreshold(30)
        ]);

        var issue = Assert.Single(issues);
        Assert.Equal(1, issue.Row);
        Assert.Equal(0, issue.OtherRow);
        Assert.Equal(["start_age"], issue.Fields);
        Assert.Equal(
            "Band 2 threshold must be greater than Band 1 threshold (15).",
            issue.Message);
    }

    [Fact]
    public void InvalidThresholdBetweenValidValuesStillChecksIncreasingOrder()
    {
        var issues = AgeBandValidation.ValidateIncreasingThresholds(
        [
            10,
            "bad",
            5
        ]);

        Assert.Equal(
            [
                "Band 2 threshold must be numeric.",
                "Band 3 threshold must be greater than Band 1 threshold (10)."
            ],
            issues.Select(issue => issue.Message));
        Assert.Equal(0, issues[1].OtherRow);
    }

    [Fact]
    public void ThresholdsRejectBooleanNonFiniteAndNegativeValues()
    {
        var issues = AgeBandValidation.ValidateIncreasingThresholds(
        [
            true,
            double.PositiveInfinity,
            double.NaN,
            -1
        ]);

        Assert.Equal(
            [
                "Band 1 threshold must be numeric.",
                "Band 2 threshold must be numeric.",
                "Band 3 threshold must be numeric.",
                "Band 4 threshold cannot be negative."
            ],
            issues.Select(issue => issue.Message));
    }

    [Fact]
    public void FractionalThresholdsAreAllowedUnlessWholeAgesAreRequired()
    {
        var fractional = AgeBandValidation.ValidateIncreasingThresholds(
        [
            new AgeBandThreshold(15.5),
            new AgeBandThreshold(20.5)
        ]);
        var whole = Assert.Single(
            AgeBandValidation.ValidateIncreasingThresholds(
            [new AgeBandThreshold(15.5)],
            requireWholeAges: true));

        Assert.Empty(fractional);
        Assert.Equal(
            "Band 1 threshold must be a whole number.",
            whole.Message);
    }

    [Fact]
    public void ThresholdBlankRowsAreReportedBeforeValueIssues()
    {
        var issues = AgeBandValidation.ValidateIncreasingThresholds(
        [
            new AgeBandThreshold(15),
            new AgeBandThreshold(),
            new AgeBandThreshold("bad"),
            new AgeBandThreshold(30)
        ]);

        Assert.Equal(
            [
                "Band 2 is blank between populated thresholds. "
                + "Remove it or complete it.",
                "Band 3 threshold must be numeric."
            ],
            issues.Select(issue => issue.Message));
    }
}
