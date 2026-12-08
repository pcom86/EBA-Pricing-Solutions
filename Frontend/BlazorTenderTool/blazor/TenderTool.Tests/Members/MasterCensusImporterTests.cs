#nullable enable

using System.Text;
using TenderTool.Application.Import;
using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Tests.Persistence;

namespace TenderTool.Tests.Members;

public sealed class MasterCensusImporterTests
{
    [Fact]
    public void ImportMapsCp1252RowsAndCapturesIdentityAndInitialSnapshot()
    {
        var state = new AppState();
        var importer = new MasterCensusImporter(state);
        var csv = "Member Name,ID number,Gender,Date of Birth,Annual salary,Status,Date of Disability,GLA Category,FC Category,GIP Category,TIP Category,Marital Status,DOB Flag,Salary Flag,Flag,Comment\n"
            + " Zo\u00eb ,A1,F,1990-01-02,\"1,250.50\",A,,1000,1001,,,M,Allow,Investigate,ignored,ignored,extra\n"
            + ",,,,,,,,,,,,,,,\n"
            + "Bob,A2,M,not-a-date,2000,A,,,,,,,,,,\n";
        var result = importer.Import(Encoding.Latin1.GetBytes(csv), "synthetic.csv", false);

        Assert.True(result.Imported);
        Assert.Equal(2, result.RowCount);
        var rows = importer.Rows;
        Assert.Equal(["Zo\u00eb", "Bob"], rows.Select(row => row.Name));
        Assert.Equal("02/01/1990", rows[0].Dob);
        Assert.Equal("not-a-date", rows[1].Dob);
        Assert.Equal(1250.5, rows[0].Salary);
        Assert.Equal(1000, rows[0].GlaCat);
        Assert.Equal(1001, rows[0].FcCat);
        Assert.Equal("", rows[0].MasterFlag);
        Assert.Equal("", rows[0].Comment);
        Assert.Equal([2, 4], rows.Select(row => row.SourceRowNumber));
        Assert.All(rows, row =>
        {
            Assert.StartsWith("member_row_", row.MemberRowId);
            Assert.Equal(MemberLineage.RowOriginCsvImport, row.RowOrigin);
        });
        var lineage = state.ActiveQuote.Members.Lineage!;
        Assert.True(MemberLineage.VerifyInitialSnapshot(lineage));
        Assert.Equal(2, lineage.InitialSnapshot!["initial_row_count"]!.GetValue<int>());
        Assert.Equal("synthetic.csv", lineage.InitialSnapshot["source_name"]!.GetValue<string>());
        var change = Assert.Single(lineage.Changes);
        Assert.Equal(MemberLineage.OperationSheetImported, change["operation"]!.GetValue<string>());
        Assert.Equal(2, change["metadata"]!["imported_row_count"]!.GetValue<int>());
        Assert.Equal(rows.Select(row => row.MemberRowId),
            change["metadata"]!["affected_member_row_ids"]!.AsArray()
                .Select(id => id!.GetValue<string>()));
    }

    [Fact]
    public void EmptyDeclinedAndRefusedImportsDoNotMutateExistingRows()
    {
        var state = new AppState();
        var members = state.ActiveQuote.Members;
        var original = new MemberRow { Name = "Existing" };
        members.SetSheetRows(MemberData.MasterSheet, [original]);
        members.SetSheetRows("Member Data - GLA", [new MemberRow { Name = "Product" }]);
        var importer = new MasterCensusImporter(state);

        Assert.False(importer.Import(Encoding.UTF8.GetBytes("Member Name\n\n"), "empty.csv", false).Imported);
        var pending = importer.Import(Encoding.UTF8.GetBytes("Member Name\nNew\n"), "new.csv", false);
        Assert.True(pending.RequiresConfirmation);
        Assert.Same(original, Assert.Single(importer.Rows));
        Assert.Null(members.Lineage);

        var accepted = importer.Import(Encoding.UTF8.GetBytes("Member Name\nNew\n"), "new.csv", true);
        Assert.True(accepted.Imported);
        Assert.Equal("New", Assert.Single(importer.Rows).Name);
        Assert.Equal(1, Assert.Single(members.Lineage!.Changes)["metadata"]!["replaced_row_count"]!.GetValue<int>());
        var snapshot = members.Lineage!.InitialSnapshot!.DeepClone();
        var refused = importer.Import(Encoding.UTF8.GetBytes("Member Name\nOther\n"), "other.csv", true);
        Assert.False(refused.Imported);
        Assert.Contains("replacement was refused", refused.Message);
        Assert.Equal("New", Assert.Single(importer.Rows).Name);
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(snapshot, members.Lineage.InitialSnapshot));
        Assert.Single(members.Lineage.Changes);
        Assert.Equal("Product", Assert.Single(members.GetSheetRows("Member Data - GLA")).Name);
    }

    [Fact]
    public void ImportRejectsMalformedCsvWithoutChangingEitherQuote()
    {
        var state = new AppState();
        var first = state.ActiveQuote;
        first.Members.SetSheetRows(MemberData.MasterSheet, [new MemberRow { Name = "First" }]);
        var second = state.AddQuote();
        var importer = new MasterCensusImporter(state);
        Assert.Throws<CensusCsvError>(() => importer.Import(
            Encoding.UTF8.GetBytes("Member Name\nBad\0value\n"), "invalid.csv", true));
        Assert.Empty(importer.Rows);
        Assert.Null(second.Members.Lineage);
        Assert.Equal("First", Assert.Single(first.Members.GetSheetRows(MemberData.MasterSheet)).Name);

        var bom = new byte[] { 0xef, 0xbb, 0xbf }
            .Concat(Encoding.UTF8.GetBytes("Member Name\nSecond\n")).ToArray();
        Assert.True(importer.Import(bom, "second.csv", false).Imported);
        Assert.Equal("Second", Assert.Single(importer.Rows).Name);
        Assert.Equal("First", Assert.Single(first.Members.GetSheetRows(MemberData.MasterSheet)).Name);
    }

    [Fact]
    public async Task ImportedRowsAndLineageSurviveSqliteRecovery()
    {
        var state = new AppState();
        var importer = new MasterCensusImporter(state);
        Assert.True(importer.Import(Encoding.UTF8.GetBytes("Member Name,ID number\nSynthetic,A1\n"),
            "synthetic.csv", false).Imported);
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
        var row = Assert.Single(restored.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet));
        Assert.Equal("Synthetic", row.Name);
        Assert.Equal(2, row.SourceRowNumber);
        Assert.Equal(MemberLineage.RowOriginCsvImport, row.RowOrigin);
        Assert.True(MemberLineage.VerifyInitialSnapshot(restored.ActiveQuote.Members.Lineage!));
        Assert.Single(restored.ActiveQuote.Members.Lineage!.Changes);
        await recovery.ReleaseAsync();
    }
}
