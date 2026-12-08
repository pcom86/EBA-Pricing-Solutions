#nullable enable

using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Tests.Persistence;

namespace TenderTool.Tests.Members;

public sealed class MemberSheetEditorTests
{
    [Fact]
    public void EditsParseValuesAllocateIdentityAndRecordOnlyChanges()
    {
        var state = new AppState();
        var editor = new MemberSheetEditor(state);
        editor.AddRow(MemberData.MasterSheet);
        var row = Assert.Single(editor.Rows(MemberData.MasterSheet));
        Assert.Empty(row.MemberRowId);

        Edit(editor, "name", "Synthetic");
        Edit(editor, "dob", "1990-01-02");
        Edit(editor, "salary", "1,250.50");
        Edit(editor, "gla_cat", "1000");
        Assert.Equal(("Synthetic", "02/01/1990", 1250.5, 1000),
            (row.Name, row.Dob, row.Salary, row.GlaCat));
        Assert.StartsWith("member_row_", row.MemberRowId);
        Assert.Equal(MemberLineage.RowOriginManualEntry, row.RowOrigin);
        var events = state.ActiveQuote.Members.Lineage!.Changes;
        Assert.Equal("row_added", events[0]["operation"]!.GetValue<string>());
        Assert.Equal("manual_edit", events[1]["change_source"]!.GetValue<string>());
        var count = events.Count;
        Edit(editor, "name", "Synthetic");
        Assert.Equal(count, events.Count);
        Edit(editor, "name", "");
        Assert.Equal("cell_cleared", events[^1]["decision"]!.GetValue<string>());
    }

    [Fact]
    public void PasteExpandsRowsSkipsReadOnlyCellsAndRecordsClipboardOrigin()
    {
        var state = new AppState();
        var editor = new MemberSheetEditor(state);
        editor.AddRow(MemberData.MasterSheet);
        editor.Paste(MemberData.MasterSheet, 0, 0, "One\tA1\tF\tbad date\t1200\r\nTwo\tA2\tM\t2001-02-03\t2500\r\n");
        var rows = editor.Rows(MemberData.MasterSheet);
        Assert.Equal(2, rows.Count);
        Assert.Equal(("One", "bad date", 1200d), (rows[0].Name, rows[0].Dob, rows[0].Salary));
        Assert.Equal(("Two", "03/02/2001", 2500d), (rows[1].Name, rows[1].Dob, rows[1].Salary));
        Assert.All(rows, row => Assert.Equal(MemberLineage.RowOriginClipboardPaste, row.RowOrigin));
        var events = state.ActiveQuote.Members.Lineage!.Changes;
        Assert.Equal(2, events.Count(e => e["operation"]!.GetValue<string>() == "row_added"));
        Assert.All(events.Where(e => e["operation"]!.GetValue<string>() == "cell_change"),
            e => Assert.Equal("clipboard_paste", e["change_source"]!.GetValue<string>()));

        var readOnly = Column(editor, MemberData.MasterSheet, "master_flag");
        editor.Paste(MemberData.MasterSheet, 0, readOnly, "ignored\tignored");
        Assert.Equal("", rows[0].MasterFlag);
        Assert.Equal("", rows[0].Comment);
        Assert.Throws<InvalidOperationException>(() => editor.Edit(MemberData.MasterSheet, 0, readOnly, "x"));
        Assert.Throws<InvalidOperationException>(() => editor.Paste(MemberData.MasterSheet, -1, 0, "x"));
    }

    [Fact]
    public void RemovalAndSheetEditsStayInTheirQuote()
    {
        var state = new AppState();
        var first = state.ActiveQuote;
        var editor = new MemberSheetEditor(state);
        editor.AddRow(MemberData.MasterSheet);
        Edit(editor, "name", "First");
        var firstRow = Assert.Single(editor.Rows(MemberData.MasterSheet));
        state.AddQuote();
        var product = editor.Sheets[1];
        editor.AddRow(product);
        editor.Edit(product, 0, Column(editor, product, "name"), "Second");
        var second = state.ActiveQuote;
        editor.RemoveRow(product, 0);
        var removed = second.Members.Lineage!.Changes[^1];
        Assert.Equal("row_removed", removed["operation"]!.GetValue<string>());
        Assert.Equal("explicit_row_delete", removed["metadata"]!["reason"]!.GetValue<string>());
        Assert.Empty(editor.Rows(product));
        Assert.Same(firstRow, Assert.Single(first.Members.GetSheetRows(MemberData.MasterSheet)));
        Assert.Equal("First", firstRow.Name);
        Assert.Empty(first.Members.GetSheetRows(product));
    }

    [Fact]
    public void InvalidNumericInputAndCalculatedCellsFollowSheetSemantics()
    {
        var editor = new MemberSheetEditor(new AppState());
        var sheet = editor.Sheets[1];
        editor.AddRow(sheet);
        editor.Edit(sheet, 0, Column(editor, sheet, "name"), "Synthetic");
        editor.Edit(sheet, 0, Column(editor, sheet, "salary"), "not a number");
        var row = Assert.Single(editor.Rows(sheet));
        Assert.Null(row.Salary);
        row.Computed["GLA"] = 1234.5;
        var calculated = editor.Columns(sheet).Single(column => column.Header == "GLA");
        Assert.Equal("1,234.50", editor.Display(row, calculated));
        Assert.Throws<InvalidOperationException>(() => editor.Edit(
            sheet, 0, editor.Columns(sheet).ToList().IndexOf(calculated), "500"));
    }

    [Fact]
    public void LegacyNoOpAndLastFieldClearAreNotReportedAsRowAdditions()
    {
        var state = new AppState();
        var row = new MemberRow { Name = "Existing" };
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [row]);
        var editor = new MemberSheetEditor(state);
        Edit(editor, "name", "Existing");
        Assert.Null(state.ActiveQuote.Members.Lineage);
        Assert.Empty(row.MemberRowId);

        Edit(editor, "name", "");
        var change = Assert.Single(MemberLineage.ChangeEvents(state.ActiveQuote.Members.Lineage!));
        Assert.Equal("cell_change", change!["operation"]!.GetValue<string>());
        Assert.Equal("Existing", change["previous_value"]!.GetValue<string>());
        Assert.Equal("", change["final_value"]!.GetValue<string>());
        Assert.Equal(MemberLineage.RowOriginLegacyBaseline, row.RowOrigin);
    }

    [Fact]
    public void ProductAssignmentEnteredBeforeMemberDetailsIsRecorded()
    {
        var state = new AppState();
        var editor = new MemberSheetEditor(state);
        var sheet = "Member Data - GLA";
        editor.AddRow(sheet);
        editor.Edit(sheet, 0, Column(editor, sheet, "category_flag"), "1000");
        editor.Edit(sheet, 0, Column(editor, sheet, "name"), "Synthetic");
        var events = MemberLineage.ChangeEvents(state.ActiveQuote.Members.Lineage!);
        Assert.Equal("row_added", events[0]!["operation"]!.GetValue<string>());
        Assert.Equal("category_flag", events[1]!["field_name"]!.GetValue<string>());
        Assert.Equal(1000, events[1]!["final_value"]!.GetValue<int>());
        editor.RemoveRow(sheet, 0);
        Assert.Equal("row_removed", MemberLineage.ChangeEvents(state.ActiveQuote.Members.Lineage!).Last()!["operation"]!.GetValue<string>());
    }

    [Fact]
    public void NonSubstantiveRecordedRowDoesNotBreakMasterReplayComparison()
    {
        var state = new AppState();
        var importer = new MasterCensusImporter(state);
        importer.Import(System.Text.Encoding.UTF8.GetBytes("Member Name\nExisting\n"), "synthetic.csv", false);
        var editor = new MemberSheetEditor(state);
        editor.AddRow(MemberData.MasterSheet);
        editor.Edit(MemberData.MasterSheet, 1, Column(editor, MemberData.MasterSheet, "dob_flag"), "Allow");
        var replay = MemberLineageReplay.CompareReplayedMasterToCurrent(state.ActiveQuote);
        Assert.True(replay.MatchesCurrent);
        Assert.Equal(1, replay.CurrentRowCount);
        editor.RemoveRow(MemberData.MasterSheet, 1);
        Assert.Equal("row_removed", MemberLineage.ChangeEvents(state.ActiveQuote.Members.Lineage!).Last()!["operation"]!.GetValue<string>());
    }

    [Fact]
    public async Task EditedSheetsAndLineageSurviveSqliteRecovery()
    {
        var state = new AppState();
        var editor = new MemberSheetEditor(state);
        editor.AddRow(MemberData.MasterSheet);
        Edit(editor, "name", "Synthetic");
        var id = Assert.Single(editor.Rows(MemberData.MasterSheet)).MemberRowId;
        var product = editor.Sheets[1];
        editor.AddRow(product);
        editor.Paste(product, 0, 0, "Product\tP1");
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(
            database, new StatePersistence(), database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var restored = new AppState();
        var recovery = new LocalAutosaveSession(restored, repository);
        await recovery.RecoverAsync(saved);
        var master = Assert.Single(restored.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet));
        Assert.Equal(("Synthetic", id), (master.Name, master.MemberRowId));
        Assert.Equal("Product", Assert.Single(restored.ActiveQuote.Members.GetSheetRows(product)).Name);
        Assert.NotEmpty(restored.ActiveQuote.Members.Lineage!.Changes);
        await recovery.ReleaseAsync();
    }

    private static void Edit(MemberSheetEditor editor, string field, string text) =>
        editor.Edit(MemberData.MasterSheet, 0, Column(editor, MemberData.MasterSheet, field), text);

    private static int Column(MemberSheetEditor editor, string sheet, string field) =>
        editor.Columns(sheet).Select((column, index) => (column, index))
            .Single(item => item.column.Field == field).index;
}
