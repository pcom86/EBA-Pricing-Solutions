#nullable enable

using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Rules;

namespace TenderTool.Tests.Members;

public sealed class MemberCensusValidationTests
{
    [Fact]
    public void ValidationUsesActiveQuoteDateAndCategoriesAndRefreshesAfterEdits()
    {
        var state = State();
        var row = Row("First", "id-1");
        row.Dob = "2016-04-01";
        row.GlaCat = 1001;
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [row]);
        var validation = new MemberCensusValidation(state, ChoiceReferenceFixture.MasterData());

        var issues = validation.Validate(MemberData.MasterSheet);
        Assert.Contains(issues, issue => issue.Field == "dob" && issue.Message == "Age below minimum (10 < 15)");
        var category = Assert.Single(issues, issue => issue.Field == nameof(MemberRow.GlaCat));
        Assert.Equal(category, MemberCensusValidation.FindIssue(issues, 0, "gla_cat"));
        Assert.True(MemberCensusValidation.NeedsAttention(row));

        row.DobFlag = "Allow";
        state.Categories.Add();
        issues = validation.Validate(MemberData.MasterSheet);
        Assert.DoesNotContain(issues, issue => issue.Field == nameof(MemberRow.GlaCat));
        Assert.Equal(ValidationSeverity.Warning, Assert.Single(issues).Severity);
        Assert.False(MemberCensusValidation.NeedsAttention(row));
        Assert.Equal("Allow", row.DobFlag);

        var originalComment = row.Comment;
        state.AddQuote();
        var other = Row("Other", "id-2");
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [other]);
        Assert.Empty(validation.Validate(MemberData.MasterSheet));
        Assert.Equal(originalComment, row.Comment);
        Assert.Throws<InvalidOperationException>(() => validation.Validate("unknown"));
    }

    [Fact]
    public void AttentionFilterKeepsOriginalIndexesAndMatchesPythonFlagSemantics()
    {
        var rows = new[]
        {
            new MemberRow { MasterFlag = "\u001c \u001f" },
            new MemberRow { DobFlag = "\u001c inve\u017ftigate \u001f" },
            new MemberRow { SalFlag = "allow" },
            new MemberRow { MasterFlag = " duplicate " },
            new MemberRow { DobFlag = "-investigate" }
        };
        Assert.Equal(new[] { 1, 3 },
            MemberCensusValidation.VisibleRows(rows, true).Select(item => item.Index));
        Assert.Equal(new[] { 0, 1, 2, 3, 4 },
            MemberCensusValidation.VisibleRows(rows, false).Select(item => item.Index));
    }

    [Fact]
    public void DuplicateAndAllowedFindingsDriveAttentionAndCanBeRefreshed()
    {
        var state = State();
        var first = Row("First", "duplicate");
        var second = Row("Second", "duplicate");
        var allowed = Row("Allowed", "unique");
        allowed.Salary = 0;
        allowed.SalFlag = "Allow";
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [first, second, allowed]);
        var validation = new MemberCensusValidation(state, ChoiceReferenceFixture.MasterData());
        var issues = validation.Validate(MemberData.MasterSheet);

        Assert.Equal(2, issues.Count(issue => issue.Field == "master_flag"));
        Assert.Equal(ValidationSeverity.Warning, Assert.Single(issues, issue => issue.Field == "salary").Severity);
        Assert.Equal(new[] { 0, 1 }, MemberCensusValidation.VisibleRows(
            state.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet), true).Select(item => item.Index));
        second.MemberId = "different";
        Assert.Single(validation.Validate(MemberData.MasterSheet));
        Assert.Empty(MemberCensusValidation.VisibleRows(
            state.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet), true));
    }

    [Theory]
    [InlineData("GLA")]
    [InlineData("FC")]
    [InlineData("GIP")]
    [InlineData("TIP")]
    [InlineData("SP")]
    public void ProductSheetValidationIdentifiesRemovedOrInvalidCategoryFlags(string family)
    {
        var state = State();
        var sheet = $"{MemberData.MasterSheet} - {family}";
        var valid = Row("Valid", "valid");
        valid.CategoryFlag = 1000;
        var missing = Row("Unassigned", "missing");
        var unknown = Row("Unknown", "unknown");
        unknown.CategoryFlag = 1001;
        var invalid = Row("Out of range", "invalid");
        invalid.CategoryFlag = 1020;
        state.ActiveQuote.Members.SetSheetRows(sheet, [valid, missing, unknown, invalid]);
        var validation = new MemberCensusValidation(state, ChoiceReferenceFixture.MasterData());

        var issues = validation.Validate(sheet);
        Assert.Equal(new[] { 2, 3 }, issues.Select(issue => issue.Index));
        Assert.All(issues, issue =>
        {
            Assert.Equal("category_flag", issue.Field);
            Assert.Equal(ValidationSeverity.Error, issue.Severity);
        });
        Assert.Equal(issues[0], MemberCensusValidation.FindIssue(issues, 2, "category_flag"));
        Assert.Equal(new[] { 2, 3 }, MemberCensusValidation.VisibleRows(
            state.ActiveQuote.Members.GetSheetRows(sheet), true).Select(item => item.Index));

        state.AddCategory();
        state.RenameCategory(1000, "Renamed");
        Assert.Single(validation.Validate(sheet));
        state.RemoveCategory(1000);
        issues = validation.Validate(sheet);
        Assert.Equal(new[] { 0, 3 }, issues.Select(issue => issue.Index));
        Assert.False(MemberCensusValidation.NeedsAttention(unknown));
        Assert.DoesNotContain("category", unknown.Comment, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task InvalidInputAndValidationFlagsSurviveSqliteRecovery()
    {
        var state = State();
        var row = Row("Synthetic", "id-1");
        row.Dob = "invalid date";
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [row]);
        new MemberCensusValidation(state, ChoiceReferenceFixture.MasterData()).Validate(MemberData.MasterSheet);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var restored = new AppState();
        var recovery = new LocalAutosaveSession(restored, repository);
        await recovery.RecoverAsync(saved);
        var recovered = Assert.Single(restored.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet));
        Assert.Equal("invalid date", recovered.Dob);
        Assert.Equal("Investigate", recovered.DobFlag);
        Assert.Contains("DOB invalid or missing", recovered.Comment);
        await recovery.ReleaseAsync();
    }

    private static AppState State()
    {
        var state = new AppState();
        state.AddCategory();
        state.Scheme = state.Scheme with
        {
            Details = state.Scheme.Details with { CalculationDate = new DateOnly(2026, 4, 1) }
        };
        return state;
    }

    private static MemberRow Row(string name, string id) => new()
    {
        Name = name,
        MemberId = id,
        Gender = "M",
        Dob = "1986-04-01",
        Salary = 250_000,
        Status = "A"
    };
}
