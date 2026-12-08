#nullable enable

using TenderTool.Domain.Quotes;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Schemes;

public static class SchemeValidator
{
    private const string InputsArea = "inputs";

    public static IReadOnlyList<ValidationIssue> Validate(
        Scheme scheme)
    {
        ArgumentNullException.ThrowIfNull(scheme);

        var issues = new List<ValidationIssue>();
        var details = scheme.Details;
        var rating = scheme.Rating;

        AddRequired(
            issues,
            nameof(SchemeDetails.SchemeName),
            details.SchemeName,
            "Scheme name is required.");

        if (details.CommencementDate is null)
        {
            issues.Add(new ValidationIssue(
                InputsArea,
                nameof(SchemeDetails.CommencementDate),
                -1,
                "Commencement date is required."));
        }

        AddRequired(
            issues,
            nameof(SchemeDetails.Broker),
            details.Broker,
            "Broker name is required.");

        AddRequired(
            issues,
            nameof(RatingSelections.RatingRegion),
            rating.RatingRegion,
            "Country is required.");

        AddRequired(
            issues,
            nameof(SchemeDetails.Doer),
            details.Doer,
            "Doer is required.");

        AddRequired(
            issues,
            nameof(SchemeDetails.Checker),
            details.Checker,
            "Checker is required.");

        AddRequired(
            issues,
            nameof(RatingSelections.PrimaryIndustry),
            rating.PrimaryIndustry,
            "Industry (primary) is required.");

        if (
            details.QuoteNumber < 1
            || details.QuoteNumber > TenderState.MaxQuotes)
        {
            issues.Add(new ValidationIssue(
                InputsArea,
                nameof(SchemeDetails.QuoteNumber),
                -1,
                $"Quote number must be between 1 and {TenderState.MaxQuotes}."));
        }

        return issues;
    }

    private static void AddRequired(
        ICollection<ValidationIssue> issues,
        string field,
        string? value,
        string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            issues.Add(new ValidationIssue(
                InputsArea,
                field,
                -1,
                message));
        }
    }
}
