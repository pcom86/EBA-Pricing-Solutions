#nullable enable

using TenderTool.Domain.Products;

namespace TenderTool.Application.Import;

internal static class CheckerConfigurationFields
{
    private static readonly IReadOnlyDictionary<int, (string Code, string? Variant)> Blocks =
        CtrFieldValues.BlockMap();

    public static void Add(CheckerSheet sheet, CheckerConfigurationContext context)
    {
        foreach (var field in context.Product.FieldsFor(context.Variant).OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            var column = Blocks.Where(item => item.Value.Code == context.Product.Code
                    && (item.Value.Variant is null || item.Value.Variant == context.Variant))
                .Select(item => item.Key).FirstOrDefault(index =>
                    CtrCatinputLayout.Row3.TryGetValue(index, out var label)
                    && CtrFieldValues.AttrFor(label) == field.Key);
            AddField(sheet, context, field, column);
        }
    }

    private static void AddField(
        CheckerSheet sheet, CheckerConfigurationContext context, FieldSpec field, int column)
    {
        var benefit = context.Benefit as IProductRuleCategory;
        ProductFieldValue? value = null;
        benefit?.TryGetFieldValue(field.Key, out value);
        var stored = CheckerConfiguration.Value(value);
        var mapped = column != 0;
        var cell = mapped ? context.Cells.GetValueOrDefault((context.CtrRow, column)) : null;
        var enabled = context.Active && field.IsRevealed(context.Benefit) && field.IsEnabled(context.Benefit);
        var suppressed = mapped && context.Active && cell is null;
        var effective = (context.Active ? context.Benefit : null)
            ?? context.DefaultBenefit;
        ProductFieldValue? effectiveValue = null;
        (effective as IProductRuleCategory)?.TryGetFieldValue(field.Key, out effectiveValue);
        var template = mapped && !suppressed && cell is not null
            && CheckerConfiguration.Value(effectiveValue).Length == 0
            && CtrCatinputLayout.CategoryInputDefaults.TryGetValue(column, out var fallback)
            && !CtrFieldValues.IsEmpty(fallback);
        var status = suppressed ? "SUPPRESSED"
            : !context.Active || !enabled
                ? stored.Length > 0 ? "INACTIVE_RETAINED"
                    : !CtrFieldValues.IsEmpty(cell) ? "DEFAULT_INACTIVE" : "INACTIVE"
                : !mapped ? "UNKNOWN" : template ? "DEFAULT_ACTIVE" : "ACTIVE";
        var explanation = Explain(status, mapped);
        CheckerConfiguration.Row(sheet, context, [field.Key, field.Label, stored,
            mapped ? CheckerConfiguration.Cell(cell) : "Not mapped", template ? "TEMPLATE_DEFAULT" : "UNKNOWN",
            status, explanation]);
    }

    private static string Explain(string status, bool mapped)
    {
        if (status == "SUPPRESSED") return "CTR cell is blank; stored value is not passed in this cell.";
        if (status == "INACTIVE_RETAINED") return "Stored value is inactive under the selected configuration; CTR may retain a value.";
        if (status == "DEFAULT_INACTIVE") return "Inactive configuration; CTR may contain a fallback value.";
        if (status == "INACTIVE") return "No value is stored or exported for this inactive configuration.";
        if (status == "DEFAULT_ACTIVE") return "CTR template fallback is active; downstream consumption is unverified.";
        if (!mapped) return "No direct CTR field mapping established; applicability downstream is unknown.";
        return "UI field is enabled; source and downstream consumption are not established.";
    }
}
