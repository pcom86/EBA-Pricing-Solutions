#nullable enable

using TenderTool.Domain.Schemes;

namespace TenderTool.Tests.Schemes;

public sealed class SchemeValidatorTests
{
    [Fact]
    public void EmptySchemeReturnsPythonParityRequiredIssues()
    {
        var issues = SchemeValidator.Validate(
            new Scheme());

        AssertIssue(
            issues,
            nameof(SchemeDetails.SchemeName),
            "Scheme name is required.");

        AssertIssue(
            issues,
            nameof(SchemeDetails.CommencementDate),
            "Commencement date is required.");

        AssertIssue(
            issues,
            nameof(SchemeDetails.Broker),
            "Broker name is required.");

        AssertIssue(
            issues,
            nameof(RatingSelections.RatingRegion),
            "Country is required.");

        AssertIssue(
            issues,
            nameof(SchemeDetails.Doer),
            "Doer is required.");

        AssertIssue(
            issues,
            nameof(SchemeDetails.Checker),
            "Checker is required.");

        AssertIssue(
            issues,
            nameof(RatingSelections.PrimaryIndustry),
            "Industry (primary) is required.");

        Assert.Equal(7, issues.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void QuoteNumberMustBeBetweenOneAndSix(
        int quoteNumber)
    {
        var scheme = ValidScheme() with
        {
            Details = ValidScheme().Details with
            {
                QuoteNumber = quoteNumber,
            },
        };

        var issues = SchemeValidator.Validate(scheme);

        AssertIssue(
            issues,
            nameof(SchemeDetails.QuoteNumber),
            "Quote number must be between 1 and 6.");
    }

    [Fact]
    public void SecondaryIndustryRemainsOptional()
    {
        var scheme = ValidScheme() with
        {
            Rating = ValidScheme().Rating with
            {
                SecondaryIndustry = string.Empty,
            },
        };

        var issues = SchemeValidator.Validate(scheme);

        Assert.DoesNotContain(
            issues,
            issue => issue.Field ==
                nameof(RatingSelections.SecondaryIndustry));
    }

    [Fact]
    public void ValidSchemeHasNoIssues()
    {
        var issues = SchemeValidator.Validate(
            ValidScheme());

        Assert.Empty(issues);
    }

    private static Scheme ValidScheme() => new()
    {
        Details = new SchemeDetails
        {
            SchemeName = "Example Scheme",
            CommencementDate = new DateOnly(2026, 4, 1),
            Broker = "Example Broker",
            Doer = "Doer Name",
            Checker = "Checker Name",
            QuoteNumber = 1,
        },
        Rating = new RatingSelections
        {
            RatingRegion = "South Africa",
            PrimaryIndustry = "Manufacturing",
        },
    };

    private static void AssertIssue(
        IReadOnlyList<
            TenderTool.Domain.Validation.ValidationIssue> issues,
        string field,
        string message)
    {
        Assert.Contains(
            issues,
            issue =>
                issue.Field == field
                && issue.Message == message
                && issue.Area == "inputs"
                && issue.Index == -1);
    }
}
