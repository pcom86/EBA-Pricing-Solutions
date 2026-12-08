#nullable enable

using TenderTool.Application.Members;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Members;

public sealed class MemberIssueNavigationTests
{
    [Fact]
    public void NavigationUsesLastDisplayedSeverityAndRowColumnOrder()
    {
        var rows = new[] { new MemberRow { MasterFlag = "Investigate" }, new MemberRow() };
        var columns = MemberData.ColumnsFor(MemberData.MasterSheet);
        var issues = new[]
        {
            new ValidationIssue("members", "salary", 0, "salary error"),
            new ValidationIssue("members", "dob", 0, "dob error"),
            new ValidationIssue("members", "salary", 0, "salary warning", ValidationSeverity.Warning),
            new ValidationIssue("members", nameof(MemberRow.GlaCat), 1, "category error"),
            new ValidationIssue("members", "gender", 3, "outside rows"),
            new ValidationIssue("members", "unknown", 0, "outside columns")
        };
        Assert.Equal(new[] { (0, 3), (1, 7) }, MemberIssueNavigation.Cells(rows, columns, issues, false, false));
        Assert.Equal(new[] { (0, 3), (0, 4), (1, 7) }, MemberIssueNavigation.Cells(rows, columns, issues, false, true));
        Assert.Equal(new[] { (0, 3), (0, 4) }, MemberIssueNavigation.Cells(rows, columns, issues, true, true));
    }

    [Fact]
    public void ForwardAndReverseStartRelativeToCurrentAndWrap()
    {
        (int Row, int Column)[] cells = [(0, 3), (0, 5), (2, 1)];
        Assert.Null(MemberIssueNavigation.Next([], null, 1));
        Assert.Equal((0, false), MemberIssueNavigation.Next(cells, null, 1));
        Assert.Equal((2, false), MemberIssueNavigation.Next(cells, null, -1));
        Assert.Equal((1, false), MemberIssueNavigation.Next(cells, (0, 4), 1));
        Assert.Equal((0, false), MemberIssueNavigation.Next(cells, (0, 4), -1));
        Assert.Equal((0, true), MemberIssueNavigation.Next(cells, (2, 1), 1));
        Assert.Equal((2, true), MemberIssueNavigation.Next(cells, (0, 3), -1));
    }
}
