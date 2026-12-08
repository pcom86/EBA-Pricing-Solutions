#nullable enable

using TenderTool.Application.Benefits;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Import;

internal static class CheckerConfigurationDetails
{
    public static void Add(CheckerSheet sheet, CheckerConfigurationContext context)
    {
        if (!CtrBenefitDetailMaps.ByProduct.TryGetValue(context.Product.Code, out var fields)) return;
        var stored = context.Quote.Benefits.GetBenefitDetail(context.Product.Code, context.Category);
        foreach (var (column, field) in fields.OrderBy(item => item.Key))
        {
            var storedValue = CheckerConfiguration.Cell(CtrBenefitDetailReader.BdGet(stored, field));
            var cell = context.Cells.GetValueOrDefault((context.CtrRow, column));
            var status = Status(context, stored, field, storedValue, cell);
            CheckerConfiguration.Row(sheet, context,
            [
                field, CtrCatinputLayout.Row3.GetValueOrDefault(column) ?? field, storedValue,
                CheckerConfiguration.Cell(cell), Source(context, field), status,
                Explanation(status, field)
            ]);
        }
    }

    private static string Source(CheckerConfigurationContext context, string field)
    {
        if (field is not ("proportion_males" or "average_annual_salary")) return "UNKNOWN";
        var stats = MemberData.FcCoveredPopulationStats(context.Quote);
        return field == "proportion_males" && stats.ProportionMales is not null
            || field == "average_annual_salary" && stats.AverageAnnualSalary is not null
                ? "DERIVED" : "UNKNOWN";
    }

    private static string Status(CheckerConfigurationContext context, IBenefitValue? detail,
        string field, string stored, CtrCellValue? cell)
    {
        var effective = detail ?? BenefitDetailFactory.NewDetail(context.Product.Code);
        var active = context.Active && IsEnabled(effective, field);
        if (!active)
            return stored.Length > 0 ? "INACTIVE_RETAINED"
                : !CtrFieldValues.IsEmpty(cell) ? "DEFAULT_INACTIVE" : "INACTIVE";
        if (context.Product.Code is "GIP" or "TIP") return "UNKNOWN";
        return detail is null ? "DEFAULT_ACTIVE" : "ACTIVE";
    }

    private static bool IsEnabled(IBenefitValue? detail, string field)
    {
        if (detail is not ExtFcBenefit extended) return true;
        if (field is "@parent_bands" or "extended_parent_dist_available")
            return ExtendedFamilyDetailEditor.IsEnabled(extended.ExtParentsSelected);
        if (field is "@family_bands" or "extended_family_dist_available")
            return ExtendedFamilyDetailEditor.IsEnabled(extended.ExtOtherFamSelected);
        return true;
    }

    private static string Explanation(string status, string field)
    {
        if (status == "INACTIVE_RETAINED") return "Value is stored but inactive; the CTR may still contain it or a fallback.";
        if (status == "DEFAULT_INACTIVE") return "Inactive configuration; CTR contains a fallback of unknown origin.";
        if (status == "INACTIVE") return "No value is stored or exported for this inactive configuration.";
        if (status == "DEFAULT_ACTIVE") return "Default detail is selected; its source and downstream consumption are unverified.";
        if (status == "UNKNOWN") return "Detail applicability and downstream consumption require review.";
        if (field is "proportion_males" or "average_annual_salary")
            return "CTR may use calculated member statistics; source is not inferred from saved state.";
        return "Selected configuration is enabled; source and downstream consumption are unverified.";
    }
}
