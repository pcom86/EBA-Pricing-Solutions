#nullable enable

using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;
using TenderTool.Web.Validation;

namespace TenderTool.Tests.Presentation;

public sealed class MemberValidationProjectionTests
{
    private const string Sheet = "Member Data - GLA";

    [Fact]
    public void ReorderedFilteredAndDeletedRowsKeepTheirOwnErrors()
    {
        var first = new MemberRow { MemberRowId = "row-a" };
        var second = new MemberRow { MemberRowId = "row-b" };
        var inserted = new MemberRow { MemberRowId = "row-c" };
        var projection = new MemberValidationProjection();
        var issue = new ValidationIssue("members", "salary", 1, "Invalid salary");
        var initial = projection.Project(Sheet, [first, second], MemberData.ColumnsFor(Sheet), [issue]);
        var target = Assert.Single(Assert.Single(initial).Targets);

        var reordered = projection.RetainCurrentRows([inserted, second, first], initial);
        Assert.Equal(target, projection.Target(Sheet, second, "salary"));
        Assert.Equal(target, Assert.Single(Assert.Single(reordered).Targets));
        Assert.Empty(projection.RetainCurrentRows([inserted, first], reordered));
        var filtered = projection.Project(Sheet, [inserted, second, first], MemberData.ColumnsFor(Sheet),
            [issue with { Index = 1 }]);
        Assert.Equal(target, Assert.Single(Assert.Single(filtered).Targets));
    }

    [Fact]
    public void MissingAndDuplicateMemberIdsRemainDistinctWithoutChangingRows()
    {
        var first = new MemberRow { MemberRowId = "duplicate" };
        var second = new MemberRow { MemberRowId = "duplicate" };
        var third = new MemberRow();
        var projection = new MemberValidationProjection();
        var rows = new[] { first, second, third };
        projection.Project(Sheet, rows, MemberData.ColumnsFor(Sheet), []);
        var identities = rows.Select(row => projection.Target(Sheet, row, "salary").ItemId).ToArray();
        Assert.Equal(3, identities.Distinct().Count());
        projection.RetainCurrentRows([third, second, first], []);
        Assert.Equal(identities, rows.Select(row => projection.Target(Sheet, row, "salary").ItemId));
        Assert.Equal("duplicate", first.MemberRowId);
        Assert.Equal("", third.MemberRowId);
        third.MemberRowId = "assigned";
        projection.RetainCurrentRows([third, first], []);
        Assert.Equal(identities[0], projection.Target(Sheet, first, "salary").ItemId);
        Assert.Equal(identities[2], projection.Target(Sheet, third, "salary").ItemId);
    }

    [Fact]
    public void UnmappedIssuesDoNotHighlightAnUnrelatedCell()
    {
        var projection = new MemberValidationProjection();
        var issues = projection.Project(Sheet, [new MemberRow()], MemberData.ColumnsFor(Sheet),
            [new ValidationIssue("members", "unknown", 0, "Summary only")]);
        Assert.Empty(issues);
    }
}
