#nullable enable

using System.Globalization;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;

namespace TenderTool.Application.Import;

internal static class CheckerSummary
{
    public static CtrWorkbookWriter.WorkbookSheet Create(AppState state, Quote quote)
    {
        var sheet = new CheckerSheet();
        var details = quote.Scheme.Details;
        sheet.Add("Checker package", "Inputs and CTR handoff; not final pricing approval.");
        sheet.Add("Pricing results", "Not included: no final pricing results are available in this package.");
        sheet.Add("Validation", "Review the Validation Findings sheet; export does not certify readiness.");
        sheet.Add("Member validation", details.CalculationDate is null
            ? "Not run: calculation date is missing." : "Run on a copy; see Validation Findings.");
        sheet.Add("CTR handoff", "See the accompanying CTR for scheme, categories, benefits and member data.");
        sheet.Add("Pricing consumption", "Downstream consumption of CTR values is not verified by this package.");
        sheet.Add("Sensitive data", "The CTR contains member data, including identifiers; restrict access.");
        sheet.Add("Value applicability", "See Product Configuration Review for stored values, CTR values, defaults and applicability.");
        sheet.Add("Inactive retained values", "Listed separately from CTR values; they are not labelled as active.");
        sheet.Add("Default values", "Active and inactive fallback values are identified where their use can be established.");
        sheet.Add("Scheme", CheckerPrivacy.Text(details.SchemeName));
        sheet.Add("Quote", CheckerPrivacy.Text(quote.Name));
        sheet.Add("Quote number", details.QuoteNumber.ToString(CultureInfo.InvariantCulture));
        sheet.Add("Prepared by", CheckerPrivacy.Text(details.Doer));
        sheet.Add("Checker", CheckerPrivacy.Text(details.Checker));
        sheet.Add("Selected product", "Category code", "Category name", "Variant");
        foreach (var category in state.Categories.Items)
            foreach (var product in quote.CategoryState.AllocatedProductCodes.Order(StringComparer.Ordinal))
                if (quote.IsProductInScope(product) && quote.IsAllocated(product, category.Id))
                    sheet.Add(CheckerPrivacy.Text(product),
                        category.Id.Value.ToString(CultureInfo.InvariantCulture),
                        CheckerPrivacy.Text(category.Name), CheckerPrivacy.Text(quote.VariantOf(product)));
        sheet.Add("Member sheet", "Non-blank rows in CTR");
        foreach (var name in MemberData.AllSheets)
            sheet.Add(name, quote.Members.GetSheetRows(name).Count(row => !row.IsBlank())
                .ToString(CultureInfo.InvariantCulture));
        return sheet.Build("Checker Summary");
    }
}
