#nullable enable

using System.Runtime.CompilerServices;
using TenderTool.Application.Members;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Web.Validation;

public sealed class MemberValidationProjection
{
    private readonly ConditionalWeakTable<MemberRow, string> _rowIds = new();
    private readonly Dictionary<MemberRow, string> _identities = [];

    public IReadOnlyList<ValidationIssue> Project(
        string sheet, IReadOnlyList<MemberRow> rows, IReadOnlyList<MemberSheetColumn> columns,
        IReadOnlyList<ValidationIssue> issues)
    {
        SetIdentities(rows);
        var projected = new List<ValidationIssue>();
        foreach (var issue in issues)
        {
            if (issue.Index < 0 || issue.Index >= rows.Count) continue;
            ValidationIssue[] singleIssue = [issue];
            foreach (var column in columns)
            {
                if (column.Field is null
                    || MemberCensusValidation.FindIssue(singleIssue, issue.Index, column.Field) is null) continue;
                var target = Target(sheet, rows[issue.Index], column.Field!);
                projected.Add(issue with { Targets = [target] });
            }
        }
        return projected;
    }

    public ValidationTarget Target(string sheet, MemberRow row, string field) =>
        new(sheet, field, _identities[row]);

    public IReadOnlyList<ValidationIssue> RetainCurrentRows(
        IReadOnlyList<MemberRow> rows, IReadOnlyList<ValidationIssue> projected)
    {
        SetIdentities(rows);
        var current = _identities.Values.ToHashSet(StringComparer.Ordinal);
        return projected.Where(issue => issue.Targets.Any(target =>
            target.ItemId is not null && current.Contains(target.ItemId))).ToArray();
    }

    private void SetIdentities(IReadOnlyList<MemberRow> rows)
    {
        _identities.Clear();
        foreach (var row in rows)
        {
            _identities[row] = _rowIds.GetValue(row, _ => Guid.NewGuid().ToString("N"));
        }
    }
}
