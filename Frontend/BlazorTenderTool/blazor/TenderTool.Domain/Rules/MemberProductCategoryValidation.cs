#nullable enable

using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Rules;

public static class MemberProductCategoryValidation
{
    public static IReadOnlyList<ValidationIssue> Validate(
        IReadOnlyList<MemberRow> rows, IEnumerable<int> validCodes)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(validCodes);
        var validSet = validCodes.ToHashSet();
        var issues = new List<ValidationIssue>();
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.IsBlank() || row.CategoryFlag is not int category) continue;
            var message = CategoryProblem(category, validSet);
            if (message is null) continue;
            issues.Add(new ValidationIssue("members", "category_flag", index, message));
            row.Comment = string.IsNullOrEmpty(row.Comment) ? message : $"{row.Comment} | {message}";
            if (row.MasterFlag != "DUPLICATE") row.MasterFlag = "Investigate";
        }
        return issues;
    }

    private static string? CategoryProblem(int category, HashSet<int> validCodes)
    {
        if (!MemberData.IsValidCategory(category))
            return $"Category flag must be {MemberData.CategoryMin}-{MemberData.CategoryMax}";
        return validCodes.Contains(category)
            ? null
            : $"Category flag {category} is not one of this scheme's categories";
    }
}
