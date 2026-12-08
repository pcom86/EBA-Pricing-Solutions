#nullable enable

using System.Globalization;
using TenderTool.Application.Benefits;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;

namespace TenderTool.Application.Import;

internal static class CheckerConfigurationOrb
{
    public static void Add(CheckerSheet sheet, CheckerConfigurationContext context, OrbMasterData masterData)
    {
        if (context.Quote.Benefits.GetBenefitDetail(context.Product.Code, context.Category)
            is not OrbProductDetail detail) return;
        var active = context.Active && ProductRules.IsOrbActive(context.Benefit as IProductRuleCategory);
        foreach (var field in masterData.Fields.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            if (field.Key is "age_band_start_age" or "flex_category_multiple") continue;
            var enabled = active && OrbDetailEditor.ShowSection(field.Section, detail)
                && OrbDetailEditor.ShowField(field.Key, detail);
            AddRow(sheet, context, [field.Key, field.Label ?? field.Key,
                OrbDetailEditor.FieldValue(detail, field.Key) ?? ""], enabled);
        }
        AddRow(sheet, context, ["age_band_start_age", "ORB age band start ages",
            string.Join("; ", detail.AgeBands.Select(band =>
                band.StartAge?.ToString(CultureInfo.InvariantCulture) ?? ""))], active);
        AddRow(sheet, context, ["flex_category_multiple", "ORB FLEX category multiples",
            string.Join("; ", detail.FlexCategories.Select(item =>
                $"{item.Label}: {item.Multiple?.ToString(CultureInfo.InvariantCulture)}"))],
            active && OrbDetailEditor.IsFlex(detail));
    }

    private static void AddRow(CheckerSheet sheet, CheckerConfigurationContext context,
        string[] values, bool active)
    {
        CheckerConfiguration.Row(sheet, context,
        [
            values[0], values[1], values[2], "Not mapped from stored ORB detail", "UNKNOWN",
            active ? "UNKNOWN" : "INACTIVE_RETAINED",
            "CTR ORB block writes template defaults, not this stored detail; downstream use is unverified."
        ]);
    }
}
