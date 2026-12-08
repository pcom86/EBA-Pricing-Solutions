#nullable enable

namespace TenderTool.Domain.Claims;

internal sealed class ClaimsInsurerValidation(
    ClaimsRuleSettings settings, ClaimsProductRule rules, IEqualityComparer<string> insurers)
{
    public void Validate(
        ClaimsProductHistory history, IReadOnlyList<ClaimsPeriod> periods, List<ClaimsFinding> findings)
    {
        if (string.IsNullOrWhiteSpace(history.CurrentInsurer))
            findings.Add(new("current-insurer-missing", ClaimsFindingSeverity.Error, history.ProductCode,
                $"{history.ProductCode} needs a current insurer."));
        if (history.InsurerChanged is null)
            findings.Add(new("insurer-change-unknown", ClaimsFindingSeverity.Error, history.ProductCode,
                $"{history.ProductCode} needs confirmation of whether the insurer changed."));
        else if (history.InsurerChanged == true && string.IsNullOrWhiteSpace(history.PreviousInsurer))
            findings.Add(new("previous-insurer-missing", ClaimsFindingSeverity.Error, history.ProductCode,
                $"{history.ProductCode} needs the previous insurer's name."));
        else if (history.InsurerChanged == false && !string.IsNullOrWhiteSpace(history.PreviousInsurer))
            findings.Add(new("insurer-change-conflict", ClaimsFindingSeverity.Error, history.ProductCode,
                $"{history.ProductCode} has a previous insurer but no insurer change is recorded."));
        CheckTransitions(history, periods, findings);
        if (rules.CheckPreviousInsurer)
            CheckDeclaredPrevious(history, periods, findings);
        if (periods.Count > 0 && !string.IsNullOrWhiteSpace(history.CurrentInsurer)
            && !insurers.Equals(history.CurrentInsurer, periods[^1].Insurer))
            findings.Add(new("current-insurer-mismatch", ClaimsFindingSeverity.Error, history.ProductCode,
                $"{history.ProductCode} latest experience is not from the stated current insurer.",
                history.CurrentInsurer));
    }

    private void CheckTransitions(
        ClaimsProductHistory history, IReadOnlyList<ClaimsPeriod> periods, List<ClaimsFinding> findings)
    {
        var segmentStart = 0;
        for (var index = 1; index < periods.Count; index++)
        {
            if (insurers.Equals(periods[index - 1].Insurer, periods[index].Insurer)) continue;
            var previous = periods[index - 1].Insurer;
            var current = periods[index].Insurer;
            var count = index - segmentStart;
            findings.Add(new("insurer-change", ClaimsFindingSeverity.Information, history.ProductCode,
                $"{history.ProductCode} insurer changed from {previous} to {current}.",
                previous, periods[index].Start, periods[index].End));
            if (history.InsurerChanged == false)
                findings.Add(new("insurer-change-conflict", ClaimsFindingSeverity.Error, history.ProductCode,
                    $"{history.ProductCode} records an insurer change but indicates there was no change."));
            if (rules.CheckPreviousInsurer && count < settings.MinimumPreviousInsurerPeriods)
                findings.Add(new("previous-history-incomplete", ClaimsFindingSeverity.Error, history.ProductCode,
                    $"{history.ProductCode} has {count} periods for previous insurer {previous}; "
                    + $"at least {settings.MinimumPreviousInsurerPeriods} are required.",
                    previous, periods[segmentStart].Start, periods[index - 1].End));
            segmentStart = index;
        }
    }

    private void CheckDeclaredPrevious(
        ClaimsProductHistory history, IReadOnlyList<ClaimsPeriod> periods, List<ClaimsFinding> findings)
    {
        if (string.IsNullOrWhiteSpace(history.PreviousInsurer)) return;
        if (insurers.Equals(history.PreviousInsurer, history.CurrentInsurer))
        {
            findings.Add(new("previous-insurer-same", ClaimsFindingSeverity.Error, history.ProductCode,
                $"{history.ProductCode} previous and current insurers are the same.", history.PreviousInsurer));
            return;
        }

        var count = periods.Count(period => insurers.Equals(period.Insurer, history.PreviousInsurer));
        if (count < settings.MinimumPreviousInsurerPeriods)
            findings.Add(new("declared-previous-history-incomplete", ClaimsFindingSeverity.Error, history.ProductCode,
                $"{history.ProductCode} has {count} periods for previous insurer {history.PreviousInsurer}; "
                + $"at least {settings.MinimumPreviousInsurerPeriods} are required.", history.PreviousInsurer));
    }
}
