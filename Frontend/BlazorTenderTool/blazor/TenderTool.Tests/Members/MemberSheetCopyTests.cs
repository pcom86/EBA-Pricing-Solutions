#nullable enable

using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Tests.Persistence;

namespace TenderTool.Tests.Members;

public sealed class MemberSheetCopyTests
{
    [Fact]
    public void CopyUsesPythonFiltersAndPreservesProjectedFieldsAndProvenance()
    {
        var state = new AppState();
        var married = Row("Married", "A", "MARRIED");
        married.GlaCat = 1000;
        married.FcCat = 1001;
        married.GipCat = 1002;
        married.TipCat = 1003;
        married.Nra = 61;
        married.HccWaiver = "Yes";
        married.Computed["value"] = "source";
        var single = Row("Single", "A", "S");
        var disabled = Row("Disabled", "DB", "M");
        var dated = Row("Dated disability", "A", "M");
        dated.DateOfDisability = "2024-01-01";
        var book = state.ActiveQuote.Members;
        book.SetSheetRows(MemberData.MasterSheet, [married, single, disabled, dated, new MemberRow()]);
        book.SetSheetRows("Member Data - FC", [Row("Old target", "A", "S")]);
        var copy = new MemberSheetCopy(state);

        Assert.Equal(MemberData.FamilyCodes, copy.Copy(MemberData.FamilyCodes));
        foreach (var family in MemberData.FamilyCodes)
        {
            var sheet = $"{MemberData.MasterSheet} - {family}";
            var rows = book.GetSheetRows(sheet);
            Assert.Equal(family == "SP" ? 1 : 2, rows.Count);
            var first = rows[0];
            Assert.NotSame(married, first);
            Assert.Equal(married.MemberRowId, first.ParentMemberRowId);
            Assert.Equal(MemberLineage.RowOriginMasterDerived, first.RowOrigin);
            Assert.Equal((61, "Yes", "source"),
                (first.Nra, first.HccWaiver, first.Computed["value"]!.GetValue<string>()));
            Assert.Equal(family switch { "FC" => 1001, "GIP" => 1002, "TIP" => 1003, _ => 1000 },
                first.CategoryFlag);
            var ev = Assert.Single(book.Lineage!.Changes,
                item => item["sheet_name"]?.GetValue<string>() == sheet);
            Assert.Equal("sheet_derived", ev["operation"]!.GetValue<string>());
            Assert.Equal(MemberData.MasterSheet, ev["metadata"]!["source_sheet"]!.GetValue<string>());
            Assert.Equal(family, ev["metadata"]!["family"]!.GetValue<string>());
            Assert.Equal(rows.Count, ev["metadata"]!["derived_row_count"]!.GetValue<int>());
            Assert.Equal(family == "FC" ? 1 : 0, ev["metadata"]!["replaced_row_count"]!.GetValue<int>());
            Assert.Equal(rows.Count, ev["metadata"]!["affected_member_row_ids"]!.AsArray().Count);
        }
        book.GetSheetRows("Member Data - GLA")[0].Computed["value"] = "changed";
        Assert.Equal("source", married.Computed["value"]!.GetValue<string>());
        Assert.Equal("source", book.GetSheetRows("Member Data - SP")[0].Computed["value"]!.GetValue<string>());
    }

    [Fact]
    public void EmptyAndSubsetSelectionOnlyChangesSelectedSheetsInActiveQuote()
    {
        var state = new AppState();
        var first = state.ActiveQuote;
        first.Members.SetSheetRows(MemberData.MasterSheet, [Row("First quote", "A", "M")]);
        state.AddQuote();
        var second = state.ActiveQuote;
        var master = Row("Second quote", "A", "M");
        var untouched = Row("Unselected", "A", "M");
        second.Members.SetSheetRows(MemberData.MasterSheet, [master]);
        second.Members.SetSheetRows("Member Data - GLA", [untouched]);
        var copy = new MemberSheetCopy(state);
        Assert.Empty(copy.Copy([]));
        Assert.Empty(master.MemberRowId);
        Assert.Null(second.Members.Lineage);
        Assert.Equal(new[] { "FC", "SP" }, copy.Copy(["SP", "FC", "FC"]));
        Assert.Same(untouched, Assert.Single(second.Members.GetSheetRows("Member Data - GLA")));
        Assert.Empty(first.Members.GetSheetRows("Member Data - FC"));
        Assert.Null(first.Members.Lineage);
        Assert.Equal(2, second.Members.Lineage!.Changes.Count);
    }

    [Fact]
    public async Task CopiedRowsAndProvenanceSurviveSqliteRecovery()
    {
        var state = new AppState();
        var master = Row("Synthetic", "A", "M");
        master.GlaCat = 1000;
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [master]);
        new MemberSheetCopy(state).Copy(["GLA"]);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var restored = new AppState();
        var recovery = new LocalAutosaveSession(restored, repository);
        await recovery.RecoverAsync(saved);
        var row = Assert.Single(restored.ActiveQuote.Members.GetSheetRows("Member Data - GLA"));
        Assert.Equal(("Synthetic", 1000, master.MemberRowId), (row.Name, row.CategoryFlag, row.ParentMemberRowId));
        Assert.Equal("sheet_derived", Assert.Single(restored.ActiveQuote.Members.Lineage!.Changes)["operation"]!.GetValue<string>());
        await recovery.ReleaseAsync();
    }

    private static MemberRow Row(string name, string status, string maritalStatus) => new()
    {
        Name = name, Status = status, MaritalStatus = maritalStatus
    };
}
