#nullable enable

using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Application.Members;

public static class MemberIssueNavigation
{
    public static IReadOnlyList<(int Row, int Column)> Cells(
        IReadOnlyList<MemberRow> rows,
        IReadOnlyList<MemberSheetColumn> columns,
        IReadOnlyList<ValidationIssue> issues,
        bool onlyAttention,
        bool includeWarnings)
    {
        var cells = new List<(int Row, int Column)>();
        var issuesByRow = issues.GroupBy(issue => issue.Index)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<ValidationIssue>)group.ToArray());
        foreach (var (_, row) in MemberCensusValidation.VisibleRows(rows, onlyAttention))
        {
            if (!issuesByRow.TryGetValue(row, out var rowIssues)) continue;
            for (var column = 0; column < columns.Count; column++)
            {
                var issue = MemberCensusValidation.FindIssue(rowIssues, row, columns[column].Field);
                if (issue is not null && (includeWarnings || issue.Severity == ValidationSeverity.Error))
                    cells.Add((row, column));
            }
        }
        return cells;
    }

    public static (int Index, bool Wrapped)? Next(
        IReadOnlyList<(int Row, int Column)> cells, (int Row, int Column)? current, int direction)
    {
        if (cells.Count == 0) return null;
        if (direction >= 0)
        {
            for (var index = 0; index < cells.Count; index++)
                if (current is null || cells[index].CompareTo(current.Value) > 0) return (index, false);
            return (0, true);
        }
        for (var index = cells.Count - 1; index >= 0; index--)
            if (current is null || cells[index].CompareTo(current.Value) < 0) return (index, false);
        return (cells.Count - 1, true);
    }
}
