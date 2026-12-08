#nullable enable

using System.Globalization;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Import;

internal static class CheckerConfiguration
{
    public static CtrWorkbookWriter.WorkbookSheet Create(
        AppState state, Quote quote, ProductRegistry products, OrbMasterData orbData)
    {
        var sheet = new CheckerSheet();
        sheet.Add("Quote", "Category", "Product", "Field", "Label", "Stored value",
            "CTR value", "Source", "Applicability", "Explanation");
        var cells = CtrCatinputWriter.Write(state, quote, products);
        for (var index = 0; index < state.Categories.Items.Count; index++)
        {
            var category = state.Categories.Items[index];
            var categoryText = $"{category.Id.Value.ToString(CultureInfo.InvariantCulture)} - {category.Name}";
            foreach (var product in products.Products.OrderBy(item => item.Code, StringComparer.Ordinal))
            {
                var context = new CheckerConfigurationContext(
                    quote, category.Id, categoryText, product, index + CtrCatinputLayout.CatRow0 + 1, cells);
                CheckerConfigurationFields.Add(sheet, context);
                CheckerConfigurationDetails.Add(sheet, context);
                CheckerConfigurationOrb.Add(sheet, context, orbData);
            }
        }
        return sheet.Build("Product Configuration Review");
    }

    public static string Cell(CtrCellValue? value) => value?.Kind switch
    {
        CtrCellValueKind.Text => value.TextValue ?? "",
        CtrCellValueKind.Integer => value.IntegerValue?.ToString(CultureInfo.InvariantCulture) ?? "",
        CtrCellValueKind.Number => value.NumberValue?.ToString(CultureInfo.InvariantCulture) ?? "",
        _ => ""
    };

    public static string Value(ProductFieldValue? value) => value?.Kind switch
    {
        ProductFieldValueKind.Text => value.Value.TextValue ?? "",
        ProductFieldValueKind.Boolean => value.Value.BooleanValue == true ? "Yes" : "No",
        ProductFieldValueKind.Integer => value.Value.IntegerValue?.ToString(CultureInfo.InvariantCulture) ?? "",
        ProductFieldValueKind.Number => value.Value.NumberValue?.ToString(CultureInfo.InvariantCulture) ?? "",
        _ => ""
    };

    public static void Row(CheckerSheet sheet, CheckerConfigurationContext context, string[] values) =>
        sheet.Add(CheckerPrivacy.Text(context.Quote.Name), CheckerPrivacy.Text(context.CategoryText),
            CheckerPrivacy.Text(context.Product.Code), CheckerPrivacy.Text(values[0]), CheckerPrivacy.Text(values[1]),
            CheckerPrivacy.Text(values[2]), CheckerPrivacy.Text(values[3]), values[4], values[5], values[6]);
}
