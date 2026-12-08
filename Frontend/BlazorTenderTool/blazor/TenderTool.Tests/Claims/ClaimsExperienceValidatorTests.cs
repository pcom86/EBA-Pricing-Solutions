#nullable enable

using TenderTool.Domain.Claims;

namespace TenderTool.Tests.Claims;

public sealed class ClaimsExperienceValidatorTests
{
    private static readonly DateOnly EvaluationDate = new(2026, 11, 30);
    private static readonly ClaimsRuleSettings Rules = new()
    {
        RecencyBasis = ClaimsRecencyBasis.ExperienceProducedOn,
        ProductApplicability = new Dictionary<string, ClaimsProductRule>
        {
            ["GLA"] = new() { RequiresHistory = true },
            ["GIP"] = new() { RequiresHistory = true },
            ["FC"] = new() { RequiresHistory = false }
        }
    };

    [Theory]
    [InlineData(2026, 5, 31, false)]
    [InlineData(2026, 5, 30, true)]
    [InlineData(2026, 5, 29, true)]
    public void RecencyIsStrictlyLessThanSixCalendarMonths(int year, int month, int day, bool stale)
    {
        var history = Complete();
        history.ExperienceProducedOn = new DateOnly(year, month, day);
        Assert.Equal(stale, Findings(history).Any(f => f.Code == "experience-stale"));
    }

    [Theory]
    [InlineData(2024, 8, 31, 2024, 2, 29, true)]
    [InlineData(2024, 8, 31, 2024, 3, 1, false)]
    [InlineData(2025, 8, 31, 2025, 2, 28, true)]
    public void RecencyHandlesMonthEndsAndLeapYears(
        int year, int month, int day, int producedYear, int producedMonth, int producedDay, bool stale)
    {
        var history = Complete();
        history.ExperienceProducedOn = new(producedYear, producedMonth, producedDay);
        var result = Validator().Validate(["GLA"], [history], new(year, month, day));
        Assert.Equal(stale, result.Findings.Any(f => f.Code == "experience-stale"));
    }

    [Fact]
    public void MissingAndFutureExperienceDatesAreErrors()
    {
        var history = Complete();
        history.ExperienceProducedOn = null;
        Assert.Contains(Findings(history), f => f.Code == "experience-date-missing");
        history.ExperienceProducedOn = EvaluationDate.AddDays(1);
        Assert.Contains(Findings(history), f => f.Code == "experience-date-future");
    }

    [Fact]
    public void ExactRecencyBoundaryIsExplainedClearly()
    {
        var history = Complete();
        history.ExperienceProducedOn = EvaluationDate.AddMonths(-6);
        Assert.Contains(Findings(history), f => f.Code == "experience-stale"
            && f.Message.Contains("exactly 6 calendar months", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    [InlineData(6, false)]
    public void MinimumCountsValidDistinctPeriodsPerProduct(int count, bool insufficient)
    {
        var history = Complete(count);
        Assert.Equal(insufficient, Findings(history).Any(f => f.Code == "minimum-periods"));
    }

    [Fact]
    public void DuplicateInvalidAndIncompletePeriodsDoNotSatisfyMinimum()
    {
        var history = Complete(3);
        history.Periods.Add(history.Periods[0].Copy());
        history.Periods.Add(new ClaimsPeriod { Start = new(2026, 5, 2), End = new(2026, 5, 1), Paid = 0, Insurer = "A" });
        history.Periods.Add(new ClaimsPeriod
        {
            Start = new(2026, 6, 1), End = new(2026, 6, 30), Insurer = "A", Premium = 100m, Exposure = 10m
        });
        var findings = Findings(history);
        Assert.Contains(findings, f => f.Code == "duplicate-period");
        Assert.Contains(findings, f => f.Code == "invalid-period");
        Assert.Contains(findings, f => f.Code == "incomplete-period");
        Assert.Contains(findings, f => f.Code == "minimum-periods" && f.Message.Contains("3 valid", StringComparison.Ordinal));
    }

    [Fact]
    public void ContinuitySortsRangesAndReportsGapsAndOverlapsSeparately()
    {
        var history = Complete(0);
        history.Periods =
        [
            Period(new(2026, 5, 1), new(2026, 5, 31)),
            Period(new(2026, 1, 1), new(2026, 1, 31)),
            Period(new(2026, 2, 1), new(2026, 2, 28)),
            Period(new(2026, 2, 20), new(2026, 3, 10)),
            Period(new(2026, 7, 1), new(2026, 7, 31))
        ];
        var findings = Findings(history);
        Assert.Equal(2, findings.Count(f => f.Code == "gap"));
        Assert.Single(findings, f => f.Code == "overlapping-periods");
    }

    [Fact]
    public void InsurerChangesRequireSufficientPreviousHistory()
    {
        var history = Complete(6);
        history.InsurerChanged = true;
        history.PreviousInsurer = "A";
        history.CurrentInsurer = "B";
        history.Periods[^1].Insurer = "B";
        var findings = Findings(history);
        Assert.Single(findings, f => f.Code == "insurer-change");
        Assert.DoesNotContain(findings, f => f.Code == "previous-history-incomplete");
        history.Periods[4].Insurer = "B";
        findings = Findings(history);
        Assert.Contains(findings, f => f.Code == "previous-history-incomplete");
        history.Periods.ForEach(period => period.Insurer = "B");
        Assert.Contains(Findings(history), f => f.Code == "declared-previous-history-incomplete");
    }

    [Fact]
    public void ProductRequirementsAreSeparateAndUnknownApplicabilityFailsClosed()
    {
        var history = Complete();
        var result = Validator().Validate(["GLA", "GIP", "FC", "TIP"], [history], EvaluationDate);
        Assert.Contains(result.Findings, f => f.ProductCode == "GIP" && f.Code == "history-missing-or-duplicate");
        Assert.Contains(result.Findings, f => f.ProductCode == "TIP" && f.Code == "applicability-unknown");
        Assert.DoesNotContain(result.Findings, f => f.ProductCode is "GLA" or "FC");
        Assert.False(result.ClaimsRequirementsMet);
    }

    [Fact]
    public void EachInsurerTransitionIsReportedAndReviewed()
    {
        var history = Complete(11);
        history.InsurerChanged = true;
        history.PreviousInsurer = "B";
        history.CurrentInsurer = "C";
        foreach (var period in history.Periods.Skip(5).Take(5)) period.Insurer = "B";
        history.Periods[^1].Insurer = "C";
        var findings = Findings(history);
        Assert.Equal(2, findings.Count(f => f.Code == "insurer-change"));
        Assert.DoesNotContain(findings, f => f.Code == "previous-history-incomplete");
        history.Periods[4].Insurer = "B";
        Assert.Contains(Findings(history), f => f.Code == "previous-history-incomplete");
    }

    [Fact]
    public void DeclaredChangeWithoutPreviousInsurerIsAnError()
    {
        var history = Complete();
        history.InsurerChanged = true;
        Assert.Contains(Findings(history), f => f.Code == "previous-insurer-missing");
    }

    [Fact]
    public void IndividualRulesCanBeConfiguredPerProduct()
    {
        var history = Complete(1);
        history.CurrentInsurer = "";
        var settings = Rules with
        {
            ProductApplicability = new Dictionary<string, ClaimsProductRule>
            {
                ["GLA"] = new()
                {
                    RequiresHistory = true, CheckMinimumPeriods = false,
                    CheckInsurers = false, CheckPreviousInsurer = false
                }
            }
        };
        var result = new ClaimsExperienceValidator(settings, StringComparer.Ordinal)
            .Validate(["GLA"], [history], EvaluationDate);
        Assert.True(result.ClaimsRequirementsMet);
        history.Periods.Clear();
        Assert.Contains(new ClaimsExperienceValidator(settings, StringComparer.Ordinal)
            .Validate(["GLA"], [history], EvaluationDate).Findings, f => f.Code == "history-empty");
    }

    [Fact]
    public void MissingInsurerAndNegativeClaimCountDoNotCountAsUsableExperience()
    {
        var history = Complete();
        history.Periods[0].Insurer = "";
        history.Periods[1].ClaimCount = -1;
        var findings = Findings(history);
        Assert.Contains(findings, f => f.Code == "incomplete-period");
        Assert.Contains(findings, f => f.Code == "invalid-claim-count");
        Assert.Contains(findings, f => f.Code == "minimum-periods" && f.Message.Contains("3 valid", StringComparison.Ordinal));
    }

    [Fact]
    public void PeriodsAfterProductionOrEvaluationAreNotUsable()
    {
        var history = Complete();
        history.ExperienceProducedOn = new(2025, 3, 31);
        Assert.Equal(2, Findings(history).Count(f => f.Code == "period-after-experience-date"));
        history.ExperienceProducedOn = EvaluationDate;
        history.Periods.Add(Period(new(2026, 12, 1), new(2026, 12, 31)));
        Assert.Contains(Findings(history), f => f.Code == "period-after-experience-date");
    }

    [Fact]
    public void RecencyBasisMustBeConfiguredAndCanRequireTheLatestPeriodEnd()
    {
        var history = Complete();
        var unspecified = new ClaimsExperienceValidator(Rules with { RecencyBasis = null }, StringComparer.Ordinal);
        Assert.Contains(unspecified.Validate(["GLA"], [history], EvaluationDate).Findings,
            f => f.Code == "recency-basis-unknown");
        var latestEnd = new ClaimsExperienceValidator(
            Rules with { RecencyBasis = ClaimsRecencyBasis.LatestPeriodEnd }, StringComparer.Ordinal);
        Assert.Contains(latestEnd.Validate(["GLA"], [history], EvaluationDate).Findings,
            f => f.Code == "experience-stale" && f.Message.Contains("latest period end", StringComparison.Ordinal));
    }

    private static ClaimsExperienceValidator Validator() => new(Rules, StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyList<ClaimsFinding> Findings(ClaimsProductHistory history) =>
        Validator().Validate(["GLA"], [history], EvaluationDate).Findings;

    private static ClaimsProductHistory Complete(int count = 5) => new()
    {
        ProductCode = "GLA", CurrentInsurer = "A", InsurerChanged = false,
        ExperienceProducedOn = EvaluationDate,
        Periods = Enumerable.Range(0, count).Select(index =>
        {
            var start = new DateOnly(2025, 1, 1).AddMonths(index);
            return Period(start, start.AddMonths(1).AddDays(-1));
        }).ToList()
    };

    private static ClaimsPeriod Period(DateOnly start, DateOnly end) =>
        new() { Start = start, End = end, Insurer = "A", Paid = 0m };
}
