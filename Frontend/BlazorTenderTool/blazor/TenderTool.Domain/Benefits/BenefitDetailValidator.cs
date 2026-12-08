#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Benefits;

internal static class BenefitDetailValidator
{
    public static List<Issue> Check(
        string code, GipTipBenefit benefit, int index, CategoryMasterData masterData)
    {
        var choices = new BenefitDetailOptions(masterData);
        var issues = new List<Issue>();
        CheckInitial(issues, code, benefit.Initial, index, choices);
        CheckExtended(issues, code, benefit.Extended, index, choices);
        AddPeriodNumericIssues(issues, code, index, "initial", benefit.Initial);
        AddPeriodNumericIssues(issues, code, index, "extended", benefit.Extended);
        CheckWaiver(issues, code, benefit, index, choices);
        CheckHcc(issues, code, benefit.Hcc, index, choices);
        return issues;
    }

    private static void CheckInitial(
        List<Issue> issues, string code, PeriodDef period, int index, BenefitDetailOptions choices)
    {
        if (!choices.DisabilityTypes.Contains(period.DisabilityType, StringComparer.Ordinal))
            issues.Add(new Issue(code, "initial.disability_type", index,
                $"Must be one of: {string.Join(", ", choices.DisabilityTypes)}."));
        if (!choices.InitialPeriods.Contains(period.InitialPeriod, StringComparer.Ordinal))
            issues.Add(new Issue(code, "initial.initial_period", index,
                $"Must be one of: {string.Join(", ", choices.InitialPeriods)}."));
        if (!choices.YesNo.Contains(period.WaiverIncluded, StringComparer.Ordinal))
            issues.Add(new Issue(code, "initial.waiver_included", index, "Must be Yes or No."));
    }

    private static void CheckExtended(
        List<Issue> issues, string code, PeriodDef period, int index, BenefitDetailOptions choices)
    {
        if (code == "GIP" && !choices.ExtendedDisabilityTypes.Contains(period.DisabilityType, StringComparer.Ordinal))
            issues.Add(new Issue(code, "extended.disability_type", index,
                $"Must be one of: {string.Join(", ", choices.ExtendedDisabilityTypes)} (GIP's Extended Period list)."));
    }

    private static void CheckWaiver(
        List<Issue> issues, string code, GipTipBenefit benefit, int index, BenefitDetailOptions choices)
    {
        if (!choices.WaiverPctSpecified.Contains(benefit.WaiverPctSpecified, StringComparer.Ordinal))
            issues.Add(new Issue(code, "waiver_pct_specified", index,
                $"Must be one of: {string.Join(", ", choices.WaiverPctSpecified)}."));
        if (!Coerce.AsBool(benefit.WaiverPctSpecified))
            return;
        issues.AddRange(ProductRules.CheckNumNonneg(code, index, "employer_waiver", benefit.EmployerWaiver));
        issues.AddRange(ProductRules.CheckNumNonneg(code, index, "employee_waiver", benefit.EmployeeWaiver));
    }

    private static void CheckHcc(
        List<Issue> issues, string code, HccWaiver hcc, int index, BenefitDetailOptions choices)
    {
        if (!choices.YesNo.Contains(hcc.Include, StringComparer.Ordinal))
            issues.Add(new Issue(code, "hcc.include", index, "Must be Yes or No."));
        if (!Coerce.AsBool(hcc.Include))
            return;
        if (!choices.HccPaymentPeriods.Contains(hcc.PaymentPeriodMonths ?? int.MinValue))
            issues.Add(new Issue(code, "hcc.payment_period_months", index,
                $"Must be one of: {string.Join(", ", choices.HccPaymentPeriods)}."));
        if (!choices.PaymentTypes.Contains(hcc.PaymentType, StringComparer.Ordinal))
            issues.Add(new Issue(code, "hcc.payment_type", index,
                $"Must be one of: {string.Join(", ", choices.PaymentTypes)}."));
        if (!choices.EscalationTypes.Contains(hcc.EscalationType, StringComparer.Ordinal))
            issues.Add(new Issue(code, "hcc.escalation_type", index,
                $"Must be one of: {string.Join(", ", choices.EscalationTypes)}."));
        issues.AddRange(ProductRules.CheckNumNonneg(code, index, "hcc.nominal_amount", hcc.NominalAmount));
        issues.AddRange(ProductRules.CheckNumNonneg(code, index, "hcc.escalation_pct", hcc.EscalationPct));
    }

    private static void AddPeriodNumericIssues(
        List<Issue> issues, string code, int index, string label, PeriodDef period)
    {
        for (var layerIndex = 0; layerIndex < period.Layers.Count; layerIndex++)
        {
            var layer = period.Layers[layerIndex];
            var layerLabel = $"{label}.layers[{layerIndex + 1}]";
            issues.AddRange(ProductRules.CheckNumNonneg(code, index, $"{layerLabel}.pct", layer.Pct));
            issues.AddRange(ProductRules.CheckNumNonneg(code, index, $"{layerLabel}.threshold", layer.Threshold));
        }

        issues.AddRange(ProductRules.CheckNumNonneg(code, index, $"{label}.plus_additional_pct", period.PlusAdditionalPct));
        issues.AddRange(ProductRules.CheckNumNonneg(code, index, $"{label}.plus_additional_threshold", period.PlusAdditionalThreshold));
        issues.AddRange(ProductRules.CheckNumNonneg(code, index, $"{label}.overall_maximum", period.OverallMaximum));
    }
}
