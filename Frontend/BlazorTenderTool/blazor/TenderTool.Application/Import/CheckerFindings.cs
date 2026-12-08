#nullable enable

using TenderTool.Application.Members;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Application.Import;

internal static class CheckerFindings
{
    public static CtrWorkbookWriter.WorkbookSheet Create(
        AppState state, Quote quote, CategoryMasterData masterData, OrbMasterData orbData)
    {
        var sheet = new CheckerSheet();
        sheet.Add("Severity", "Area / sheet", "Field", "Zero-based row / category code", "Finding");
        var copy = new Quote(quote.Name, quote.Scheme.Copy(), quote.Benefits.Copy(),
            quote.Members.Copy(), quote.CategoryState);
        foreach (var issue in Validation.ValidateQuote(copy, state.Categories, masterData, orbData, false))
            Add(sheet, issue.Area, issue);
        var date = quote.Scheme.Details.CalculationDate;
        if (date is null)
            sheet.Add("Warning", "Member data", "", "", "Member validation not run: calculation date is missing.");
        else
            AddMemberFindings(sheet, state, copy, masterData, date.Value);
        return sheet.Build("Validation Findings");
    }

    private static void AddMemberFindings(
        CheckerSheet sheet, AppState state, Quote copy, CategoryMasterData masterData, DateOnly date)
    {
        foreach (var name in MemberData.AllSheets)
        {
            var issues = MemberCensusValidation.Validate(name, copy.Members.GetSheetRows(name), date,
                state.Categories.Codes.Select(category => category.Value), masterData);
            foreach (var issue in issues) Add(sheet, name, issue);
        }
    }

    private static void Add(CheckerSheet sheet, string area, ValidationIssue issue) =>
        sheet.Add(issue.Severity.ToString(), CheckerPrivacy.Text(area), CheckerPrivacy.Text(issue.Field),
            issue.Index < 0 ? "" : issue.Index.ToString(System.Globalization.CultureInfo.InvariantCulture),
            CheckerPrivacy.Text(issue.Message));
}
