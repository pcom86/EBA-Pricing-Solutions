#nullable enable

using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Validation;
using BenefitAgeBand = TenderTool.Domain.Benefits.AgeBand;

namespace TenderTool.Domain.Rules;

public static class AgeBandIntegration
{
    public static IReadOnlyList<Issue> ValidateExtFcBands(
        string productCode,
        ExtFcBenefit? detail,
        int categoryCode)
    {
        if (detail is null)
        {
            return [];
        }

        var issues = new List<Issue>();
        if (Coerce.AsBool(detail.ExtParentsSelected) && detail.ParentBands is not null)
        {
            issues.AddRange(ValidateExtFcBandCollection(
                productCode,
                detail.ParentBands,
                categoryCode,
                "parent_bands"));
        }

        if (Coerce.AsBool(detail.ExtOtherFamSelected) && detail.FamilyBands is not null)
        {
            issues.AddRange(ValidateExtFcBandCollection(
                productCode,
                detail.FamilyBands,
                categoryCode,
                "family_bands"));
        }

        return issues;
    }

    public static IReadOnlyList<Issue> ValidateOrbAgeBands(
        string productCode,
        OrbProductDetail? detail,
        int categoryCode)
    {
        if (detail?.AgeBands is not { } bands)
        {
            return [];
        }

        var findings = AgeBandValidation.ValidateIncreasingThresholds(
            bands.Select(band =>
                band is null ? null : new AgeBandThreshold(band.StartAge)),
            valueAttr: "start_age",
            requireAtLeastOne: false,
            requireWholeAges: false);

        return findings
            .Select(finding => ToIssue(
                productCode,
                categoryCode,
                "age_bands",
                finding))
            .ToArray();
    }

    public static IReadOnlyList<Issue> ValidateRichAgeBands(
        string productCode,
        IBenefitValue? detail,
        int categoryCode) =>
        detail switch
        {
            ExtFcBenefit extFc =>
                ValidateExtFcBands(productCode, extFc, categoryCode),
            OrbProductDetail orb =>
                ValidateOrbAgeBands(productCode, orb, categoryCode),
            _ => []
        };

    private static IReadOnlyList<Issue> ValidateExtFcBandCollection(
        string productCode,
        IEnumerable<BenefitAgeBand?> bands,
        int categoryCode,
        string fieldPrefix)
    {
        var findings = AgeBandValidation.ValidateInclusiveRanges(
            bands.Select(band => band is null
                ? null
                : new AgeBandRange(
                    StartAge: band.StartAge,
                    EndAge: band.EndAge,
                    Cover: band.Cover)),
            startAttr: "start_age",
            endAttr: "end_age",
            valueAttrs: ["cover"],
            requireAtLeastOne: false,
            requireWholeAges: true,
            allowGaps: true);

        return findings
            .Select(finding => ToIssue(
                productCode,
                categoryCode,
                fieldPrefix,
                finding))
            .ToArray();
    }

    private static Issue ToIssue(
        string productCode,
        int categoryCode,
        string fieldPrefix,
        BandIssue finding)
    {
        var field = finding.Row < 0
            ? fieldPrefix
            : $"{fieldPrefix}.{finding.Row}."
                + (finding.Fields.Count == 0 ? "" : finding.Fields[0]);
        field = field.TrimEnd('.');
        var targets = finding.Row < 0 || finding.Fields.Count == 0
            ? Array.Empty<ValidationTarget>()
            : finding.Fields.Select(attribute => new ValidationTarget(
                productCode, $"{fieldPrefix}.{finding.Row}.{attribute}",
                categoryCode.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToArray();
        return new Issue(
            productCode,
            field,
            categoryCode,
            finding.Message)
        {
            Targets = targets,
            RelatedRow = finding.OtherRow
        };
    }
}
