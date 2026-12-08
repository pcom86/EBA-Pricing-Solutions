#nullable enable

namespace TenderTool.Domain.Claims;

public sealed class ClaimsExperienceValidator(ClaimsRuleSettings settings, IEqualityComparer<string> insurerComparer)
{
    public ClaimsValidationResult Validate(
        IEnumerable<string> selectedProducts, IEnumerable<ClaimsProductHistory> histories, DateOnly evaluationDate)
    {
        ArgumentNullException.ThrowIfNull(selectedProducts);
        ArgumentNullException.ThrowIfNull(histories);
        ArgumentNullException.ThrowIfNull(insurerComparer);
        settings.Validate();
        var findings = new List<ClaimsFinding>();
        var byProduct = histories.GroupBy(history => history.ProductCode, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        foreach (var product in selectedProducts.Distinct(StringComparer.Ordinal))
            ValidateProduct(product, byProduct.GetValueOrDefault(product) ?? [], evaluationDate, findings);
        return new ClaimsValidationResult(findings);
    }

    private void ValidateProduct(
        string product, IReadOnlyList<ClaimsProductHistory> histories,
        DateOnly evaluationDate, List<ClaimsFinding> findings)
    {
        if (!settings.ProductApplicability.TryGetValue(product, out var rules)
            || rules.RequiresHistory is null)
        {
            findings.Add(new("applicability-unknown", ClaimsFindingSeverity.Error, product,
                $"Claims requirements for {product} have not been configured; manual review is required."));
            return;
        }

        if (rules.RequiresHistory == false) return;
        if (histories.Count != 1)
        {
            findings.Add(new("history-missing-or-duplicate", ClaimsFindingSeverity.Error, product,
                histories.Count == 0 ? $"Claims experience has not been supplied for {product}."
                    : $"{product} has more than one claims history."));
            return;
        }

        var history = histories[0];
        var periods = ClaimsPeriodValidation.Validate(history, evaluationDate, findings);
        if (rules.CheckRecency) CheckRecency(history, periods, evaluationDate, findings);
        if (rules.CheckMinimumPeriods && periods.Count < settings.MinimumPeriods)
            findings.Add(new("minimum-periods", ClaimsFindingSeverity.Error, product,
                $"{product} has {periods.Count} valid experience periods; at least {settings.MinimumPeriods} are required."));
        else if (!rules.CheckMinimumPeriods && periods.Count == 0)
            findings.Add(new("history-empty", ClaimsFindingSeverity.Error, product,
                $"{product} has no usable claims experience periods."));
        if (rules.CheckContinuity)
            ClaimsPeriodValidation.CheckContinuity(product, periods, findings);
        if (rules.CheckInsurers || rules.CheckPreviousInsurer)
            new ClaimsInsurerValidation(settings, rules, insurerComparer).Validate(history, periods, findings);
    }

    private void CheckRecency(
        ClaimsProductHistory history, IReadOnlyList<ClaimsPeriod> periods,
        DateOnly evaluationDate, List<ClaimsFinding> findings)
    {
        if (settings.RecencyBasis is null)
        {
            findings.Add(new("recency-basis-unknown", ClaimsFindingSeverity.Error, history.ProductCode,
                $"{history.ProductCode} claims recency reference has not been configured; manual review is required."));
            return;
        }

        if (settings.RecencyBasis is ClaimsRecencyBasis.ExperienceProducedOn or ClaimsRecencyBasis.Both)
            CheckDate(history.ProductCode, history.ExperienceProducedOn, "production date", evaluationDate, findings);
        if (settings.RecencyBasis is ClaimsRecencyBasis.LatestPeriodEnd or ClaimsRecencyBasis.Both)
            CheckDate(history.ProductCode, periods.LastOrDefault()?.End, "latest period end", evaluationDate, findings);
    }

    private void CheckDate(
        string product, DateOnly? date, string label, DateOnly evaluationDate, List<ClaimsFinding> findings)
    {
        if (date is null)
            findings.Add(new("experience-date-missing", ClaimsFindingSeverity.Error, product,
                $"{product} needs an experience {label}."));
        else if (date > evaluationDate)
            findings.Add(new("experience-date-future", ClaimsFindingSeverity.Error, product,
                $"{product} experience {label} is in the future.", Start: date));
        else if (date <= evaluationDate.AddMonths(-settings.RecencyMonths))
        {
            var cutoff = evaluationDate.AddMonths(-settings.RecencyMonths);
            var age = date == cutoff ? "exactly" : "more than";
            findings.Add(new("experience-stale", ClaimsFindingSeverity.Error, product,
                $"{product} experience {label} is {age} {settings.RecencyMonths} calendar months old.",
                Start: date, End: evaluationDate));
        }
    }
}
