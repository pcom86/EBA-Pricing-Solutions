#nullable enable

using TenderTool.Domain.Schemes;
using TenderTool.Domain.Validation;

namespace TenderTool.Web.Validation;

public static class SchemeValidationPresentation
{
    public static ValidationIssue Present(ValidationIssue issue) => issue.Field switch
    {
        nameof(SchemeDetails.SchemeName) or nameof(SchemeDetails.CommencementDate)
            or nameof(SchemeDetails.Broker) or nameof(SchemeDetails.Doer)
            or nameof(SchemeDetails.Checker) or nameof(SchemeDetails.QuoteNumber)
            or nameof(RatingSelections.RatingRegion) or nameof(RatingSelections.PrimaryIndustry) =>
            LegacyValidationAdapter.Field(issue, new ValidationTarget("scheme", issue.Field)),
        _ => issue
    };
}
