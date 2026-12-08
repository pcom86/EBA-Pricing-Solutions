#nullable enable

namespace TenderTool.Domain.Claims;

internal static class ClaimsPeriodValidation
{
    public static IReadOnlyList<ClaimsPeriod> Validate(
        ClaimsProductHistory history, DateOnly evaluationDate, List<ClaimsFinding> findings)
    {
        var usable = new List<ClaimsPeriod>();
        var periods = new HashSet<(DateOnly Start, DateOnly End)>();
        foreach (var period in history.Periods)
        {
            if (!HasValidDates(history, period, evaluationDate, findings)) continue;

            if (period.ClaimCount < 0)
            {
                findings.Add(new("invalid-claim-count", ClaimsFindingSeverity.Error, history.ProductCode,
                    $"{history.ProductCode} has a negative claim count.",
                    period.Insurer, period.Start, period.End));
                continue;
            }

            if (!period.HasExperience || string.IsNullOrWhiteSpace(period.Insurer))
            {
                findings.Add(new("incomplete-period", ClaimsFindingSeverity.Error, history.ProductCode,
                    $"{history.ProductCode} has a period without an insurer or a claims amount or count.",
                    period.Insurer, period.Start, period.End));
                continue;
            }

            if (!periods.Add((period.Start!.Value, period.End!.Value)))
            {
                findings.Add(new("duplicate-period", ClaimsFindingSeverity.Error, history.ProductCode,
                    $"{history.ProductCode} has a duplicate claims period.",
                    period.Insurer, period.Start, period.End));
                continue;
            }

            usable.Add(period);
        }

        return usable.OrderBy(period => period.Start).ThenBy(period => period.End).ToArray();
    }

    private static bool HasValidDates(
        ClaimsProductHistory history, ClaimsPeriod period, DateOnly evaluationDate, List<ClaimsFinding> findings)
    {
        if (period.Start is null || period.End is null || period.Start > period.End)
        {
            findings.Add(new("invalid-period", ClaimsFindingSeverity.Error, history.ProductCode,
                $"{history.ProductCode} has an incomplete or reversed claims period.",
                period.Insurer, period.Start, period.End));
            return false;
        }

        if (period.End <= evaluationDate && !(period.End > history.ExperienceProducedOn)) return true;
        findings.Add(new("period-after-experience-date", ClaimsFindingSeverity.Error, history.ProductCode,
            $"{history.ProductCode} has a claims period ending after the experience date or review date.",
            period.Insurer, period.Start, period.End));
        return false;
    }

    public static void CheckContinuity(
        string product, IReadOnlyList<ClaimsPeriod> periods, List<ClaimsFinding> findings)
    {
        if (periods.Count < 2) return;
        var furthest = periods[0];
        foreach (var current in periods.Skip(1))
        {
            var previousEnd = furthest.End!.Value;
            var nextStart = current.Start!.Value;
            if (nextStart <= previousEnd)
                findings.Add(new("overlapping-periods", ClaimsFindingSeverity.Error, product,
                    $"{product} claims periods overlap.", current.Insurer, nextStart, previousEnd));
            else if (previousEnd != DateOnly.MaxValue && nextStart > previousEnd.AddDays(1))
                findings.Add(new("gap", ClaimsFindingSeverity.Error, product,
                    $"{product} claims history has a gap between {previousEnd:d MMMM yyyy} and {nextStart:d MMMM yyyy}.",
                    current.Insurer, previousEnd, nextStart));
            if (current.End > furthest.End) furthest = current;
        }
    }
}
