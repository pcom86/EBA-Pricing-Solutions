#nullable enable

using System.Globalization;
using System.Text.RegularExpressions;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Import;

public static class CtrBenefitDetailReader
{
    private static readonly Regex LayerPath = new(
        @"^layers\[(\d+)\]\.(pct|threshold)$",
        RegexOptions.CultureInvariant);

    public static string NumText(int? value) =>
        value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    public static string NumText(decimal? value) =>
        value?.ToString("G29", CultureInfo.InvariantCulture) ?? string.Empty;

    public static string BandsToText(IReadOnlyList<AgeBand>? bands) =>
        bands is null
            ? string.Empty
            : string.Join(
                "; ",
                bands.Select(band => string.Join(
                    ", ",
                    NumText(band.StartAge),
                    NumText(band.EndAge),
                    NumText(band.Cover))));

    public static CtrCellValue? BdGet(IBenefitValue? detail, string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.StartsWith('@'))
        {
            return GetBands(detail, path[1..]);
        }

        return detail switch
        {
            GipTipBenefit gipTip => GetGipTip(gipTip, path),
            ExtFcBenefit extendedFamily => GetExtendedFamily(extendedFamily, path),
            _ => null
        };
    }

    public static CtrCellValue BdValue(IBenefitValue? detail, string path)
    {
        var value = BdGet(detail, path);
        if (value is not null)
        {
            return value;
        }

        return path.StartsWith('@')
            ? CtrCellValue.Text(string.Empty)
            : CtrCellValue.Integer(0);
    }

    private static CtrCellValue? GetBands(IBenefitValue? detail, string name)
    {
        if (detail is not ExtFcBenefit extendedFamily)
        {
            return null;
        }

        var bands = name switch
        {
            "parent_bands" => extendedFamily.ParentBands,
            "family_bands" => extendedFamily.FamilyBands,
            _ => null
        };
        return bands is null ? null : CtrCellValue.Text(BandsToText(bands));
    }

    private static CtrCellValue? GetGipTip(GipTipBenefit detail, string path)
    {
        if (path is "employer_waiver" or "employee_waiver" or "waiver_pct_specified")
        {
            return path switch
            {
                "employer_waiver" => Number(detail.EmployerWaiver),
                "employee_waiver" => Number(detail.EmployeeWaiver),
                _ => CtrCellValue.Text(detail.WaiverPctSpecified)
            };
        }

        var separator = path.IndexOf('.');
        if (separator < 0)
        {
            return null;
        }

        var section = path[..separator];
        var field = path[(separator + 1)..];
        if (section == "hcc")
        {
            return GetHcc(detail.Hcc, field);
        }

        var period = section switch
        {
            "initial" => detail.Initial,
            "extended" => detail.Extended,
            _ => null
        };
        return period is null ? null : GetPeriod(period, field);
    }

    private static CtrCellValue? GetPeriod(PeriodDef period, string field)
    {
        if (field.StartsWith("layers["))
        {
            return GetLayer(period, field);
        }

        return field switch
        {
            "disability_type" => CtrCellValue.Text(period.DisabilityType),
            "initial_period" => CtrCellValue.Text(period.InitialPeriod),
            "plus_additional_pct" => Number(period.PlusAdditionalPct),
            "plus_additional_threshold" => Number(period.PlusAdditionalThreshold),
            "overall_maximum" => Number(period.OverallMaximum),
            _ => null
        };
    }

    private static CtrCellValue? GetLayer(PeriodDef period, string field)
    {
        var match = LayerPath.Match(field);
        if (!match.Success
            || !int.TryParse(
                match.Groups[1].Value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var index)
            || index >= period.Layers.Count)
        {
            return null;
        }

        var layer = period.Layers[index];
        return match.Groups[2].Value == "pct"
            ? Number(layer.Pct)
            : Number(layer.Threshold);
    }

    private static CtrCellValue? GetHcc(HccWaiver hcc, string field) =>
        field switch
        {
            "include" => CtrCellValue.Text(hcc.Include),
            "payment_period_months" => Integer(hcc.PaymentPeriodMonths),
            "payment_type" => CtrCellValue.Text(hcc.PaymentType),
            "nominal_amount" => Number(hcc.NominalAmount),
            "escalation_type" => CtrCellValue.Text(hcc.EscalationType),
            "escalation_pct" => Number(hcc.EscalationPct),
            _ => null
        };

    private static CtrCellValue? GetExtendedFamily(
        ExtFcBenefit detail,
        string path) =>
            path switch
            {
                "ext_other_fam_selected" => CtrCellValue.Text(detail.ExtOtherFamSelected),
                "ext_parents_selected" => CtrCellValue.Text(detail.ExtParentsSelected),
                "proportion_males" => Number(detail.ProportionMales),
                "average_annual_salary" => Number(detail.AverageAnnualSalary),
                "extended_parent_dist_available" =>
                    CtrCellValue.Text(detail.ExtendedParentDistAvailable),
                "extended_family_dist_available" =>
                    CtrCellValue.Text(detail.ExtendedFamilyDistAvailable),
                _ => null
            };

    private static CtrCellValue? Number(decimal? value) =>
        value is { } number ? CtrCellValue.Number((double)number) : null;

    private static CtrCellValue? Integer(int? value) =>
        value is { } number ? CtrCellValue.Integer(number) : null;
}
