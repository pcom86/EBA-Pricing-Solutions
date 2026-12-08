#nullable enable

using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Tests.Persistence;
using TenderTool.Tests.Rules;

namespace TenderTool.Tests.Members;

public sealed class MemberCleanupTests
{
    [Fact]
    public void ApplyRecordsAcceptedAndRejectedSuggestionsAndRemovesSelectedDuplicates()
    {
        var state = State();
        var rows = new[]
        {
            Row("First", "8003010123087", " m ", "active"),
            Row("Second", "8003010123087", "F", "A"),
            Row("Third", "8003010123087", "F", "A")
        };
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, rows);
        var cleanup = Cleanup(state);
        var (suggestions, groups) = cleanup.Preview(MemberData.MasterSheet);
        Assert.Equal(new[] { 0, 1, 2 }, Assert.Single(groups).Rows);
        Assert.Equal("F", suggestions[new(0, "gender")].Proposed);
        Assert.Equal("01/03/1980", suggestions[new(0, "dob")].Proposed);
        Assert.Null(state.ActiveQuote.Members.Lineage);

        cleanup.Apply(MemberData.MasterSheet, suggestions, [new(0, "gender"), new(0, "status")], [2, 1]);

        Assert.Same(rows[0], Assert.Single(state.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet)));
        Assert.Equal(("F", "A", ""), (rows[0].Gender, rows[0].Status, rows[0].Dob));
        var events = state.ActiveQuote.Members.Lineage!.Changes;
        var gender = Assert.Single(events, item => item["field_name"]?.GetValue<string>() == "gender"
            && item["member_row_id"]?.GetValue<string>() == rows[0].MemberRowId);
        Assert.Equal("accepted", gender["decision"]!.GetValue<string>());
        Assert.Equal("derived_id", gender["suggestion_source"]!.GetValue<string>());
        var status = Assert.Single(events, item => item["field_name"]?.GetValue<string>() == "status"
            && item["member_row_id"]?.GetValue<string>() == rows[0].MemberRowId);
        Assert.Equal("rule", status["suggestion_source"]!.GetValue<string>());
        Assert.Equal(MemberData.RuleStatusWord, status["rule_version"]!.GetValue<string>());
        var dob = Assert.Single(events, item => item["field_name"]?.GetValue<string>() == "dob"
            && item["member_row_id"]?.GetValue<string>() == rows[0].MemberRowId);
        Assert.Equal("rejected", dob["decision"]!.GetValue<string>());
        Assert.Equal("", dob["final_value"]!.GetValue<string>());
        var removals = events.Where(item => item["operation"]!.GetValue<string>() == "duplicate_row_removed").ToArray();
        Assert.Equal(new[] { rows[2].MemberRowId, rows[1].MemberRowId },
            removals.Select(item => item["member_row_id"]!.GetValue<string>()));
    }

    [Fact]
    public void StaleOrInvalidSelectionIsRejectedBeforeMutation()
    {
        var state = State();
        var row = Row("First", "not-an-id", "male", "active");
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [row]);
        var cleanup = Cleanup(state);
        var (suggestions, _) = cleanup.Preview(MemberData.MasterSheet);
        Assert.Throws<InvalidOperationException>(() =>
            cleanup.Apply(MemberData.MasterSheet, suggestions, [new(99, "gender")], []));
        Assert.Throws<InvalidOperationException>(() =>
            cleanup.Apply(MemberData.MasterSheet, suggestions, [], [0]));
        row.Gender = "female";
        Assert.Throws<InvalidOperationException>(() =>
            cleanup.Apply(MemberData.MasterSheet, suggestions, suggestions.Keys.ToArray(), []));
        Assert.Equal(("female", "active"), (row.Gender, row.Status));
        Assert.Null(state.ActiveQuote.Members.Lineage);
    }

    [Fact]
    public void ClearRecordsAffectedIdentitiesAndDoesNotTouchOtherSheetsOrQuotes()
    {
        var state = State();
        var firstQuote = state.ActiveQuote;
        var row = Row("First", "id", "M", "A");
        var product = MemberData.AllSheets[1];
        firstQuote.Members.SetSheetRows(MemberData.MasterSheet, [row, new MemberRow()]);
        firstQuote.Members.SetSheetRows(product, [Row("Product", "other", "F", "A")]);
        state.AddQuote();
        var secondQuote = state.ActiveQuote;
        secondQuote.Members.SetSheetRows(MemberData.MasterSheet, [Row("Second", "id2", "M", "A")]);
        Cleanup(state).Clear(MemberData.MasterSheet);
        var ev = Assert.Single(secondQuote.Members.Lineage!.Changes);
        Assert.Equal("sheet_cleared", ev["operation"]!.GetValue<string>());
        Assert.Single(ev["metadata"]!["affected_member_row_ids"]!.AsArray());
        Assert.Equal(1, ev["metadata"]!["removed_row_count"]!.GetValue<int>());
        Assert.Empty(secondQuote.Members.GetSheetRows(MemberData.MasterSheet));
        Assert.Same(row, firstQuote.Members.GetSheetRows(MemberData.MasterSheet)[0]);
        Assert.Single(firstQuote.Members.GetSheetRows(product));
        Assert.Null(firstQuote.Members.Lineage);
    }

    [Fact]
    public async Task CleanupValuesAndLineageSurviveSqliteRecovery()
    {
        var state = State();
        var row = Row("Synthetic", "not-an-id", "male", "active");
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [row]);
        var cleanup = Cleanup(state);
        var (suggestions, _) = cleanup.Preview(MemberData.MasterSheet);
        cleanup.Apply(MemberData.MasterSheet, suggestions, suggestions.Keys.ToArray(), []);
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
        Assert.Equal(("M", "A", row.MemberRowId), (recovered.Gender, recovered.Status, recovered.MemberRowId));
        Assert.Equal(2, restored.ActiveQuote.Members.Lineage!.Changes.Count);
        await recovery.ReleaseAsync();
    }

    private static AppState State()
    {
        var state = new AppState();
        state.Scheme = state.Scheme with
        {
            Details = state.Scheme.Details with { CalculationDate = new DateOnly(2026, 3, 1) }
        };
        return state;
    }

    private static MemberCleanup Cleanup(AppState state) =>
        new(state, ChoiceReferenceFixture.MasterData(), new MemberSheetEditor(state));

    private static MemberRow Row(string name, string id, string gender, string status) => new()
    {
        Name = name, MemberId = id, Gender = gender, Status = status
    };
}
