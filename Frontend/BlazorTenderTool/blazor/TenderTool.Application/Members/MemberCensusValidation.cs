#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Application.Members;

public sealed class MemberCensusValidation(AppState state, CategoryMasterData masterData)
{
    public IReadOnlyList<ValidationIssue> Validate(string sheet)
    {
        return Validate(sheet, state.ActiveQuote.Members.GetSheetRows(sheet),
            state.ActiveQuote.Scheme.Details.CalculationDate,
            state.Categories.Codes.Select(category => category.Value), masterData);
    }

    public static IReadOnlyList<ValidationIssue> Validate(
        string sheet, IReadOnlyList<MemberRow> rows, DateOnly? calculationDate,
        IEnumerable<int> validCodes, CategoryMasterData masterData)
    {
        if (!MemberData.AllSheets.Contains(sheet, StringComparer.Ordinal))
            throw new InvalidOperationException("The selected member sheet is not available.");
        var codes = validCodes.ToArray();
        var issues = MemberData.ValidateCensus(rows, calculationDate, masterData, codes).ToList();
        if (sheet != MemberData.MasterSheet)
            issues.AddRange(MemberProductCategoryValidation.Validate(rows, codes));
        return issues;
    }

    public static bool NeedsAttention(MemberRow row) =>
        (row.MasterFlag ?? string.Empty).Any(character =>
            !char.IsWhiteSpace(character) && character is not (>= '\u001c' and <= '\u001f'))
        || IsInvestigate(row.DobFlag)
        || IsInvestigate(row.SalFlag);

    public static ICollection<(MemberRow Row, int Index)> VisibleRows(
        IReadOnlyList<MemberRow> rows, bool onlyAttention) =>
        rows.Select((row, index) => (row, index))
            .Where(item => !onlyAttention || NeedsAttention(item.row))
            .ToArray();

    public static ValidationIssue? FindIssue(
        IReadOnlyList<ValidationIssue> issues, int row, string? field)
    {
        var validationField = field switch
        {
            "gla_cat" => nameof(MemberRow.GlaCat),
            "fc_cat" => nameof(MemberRow.FcCat),
            "gip_cat" => nameof(MemberRow.GipCat),
            "tip_cat" => nameof(MemberRow.TipCat),
            _ => field
        };
        return issues.LastOrDefault(issue => issue.Index == row && issue.Field == validationField);
    }

    private static bool IsInvestigate(string? value) =>
        value is not null && !value.Contains('-') && !value.Contains('_')
        && MemberData.StatusKey(value) == "INVESTIGATE";
}
