#nullable enable

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Import;
using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class MasterCensusProjectionTests
{
    private const string Csv =
        "Member Name,ID number,Gender,Date of Birth,Annual salary,Status,Date of Disability,GLA Category,FC Category,GIP Category,TIP Category,Marital Status,DOB Flag,Salary Flag,Flag,Comment\n"
        + "Alice,A1,F,1990-01-02,1250.50,A,,1000,1001,1000,1001,M,Allow,Investigate,ignored,ignored\n"
        + "Bob,B2,M,1985-03-04,2000,A,,1001,1000,1001,1000,S,Investigate,Allow,ignored,ignored\n";

    [Fact]
    public void ImportResultSchemaRequiresReviewWhenItChanges()
    {
        var properties = typeof(MasterCensusImportResult).GetProperties()
            .Select(property => property.Name).Order(StringComparer.Ordinal);
        Assert.Equal(["Imported", "Message", "RequiresConfirmation", "RowCount"], properties);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ImportReplacesOnlyMasterAndSurvivesTransferAndRecovery(bool confirmed)
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = NewState(registry);
        var members = state.ActiveQuote.Members;
        if (!confirmed) members.SetSheetRows(MemberData.MasterSheet, []);
        var oldMembers = members.Copy();
        var replacedRows = oldMembers.GetSheetRows(MemberData.MasterSheet).Count(row => !row.IsBlank());
        var before = WholeTenderToolStateProjection.Project(state, registry);
        var oldLineage = members.Lineage!;
        var oldEvents = oldLineage.Changes.Select(item => item.DeepClone()).ToArray();
        var result = new MasterCensusImporter(state).Import(Encoding.UTF8.GetBytes(Csv), "synthetic.csv", confirmed);
        Assert.True(result.Imported);
        Assert.Equal(2, result.RowCount);

        var actualRows = members.GetSheetRows(MemberData.MasterSheet);
        Assert.Equal(2, actualRows.Count);
        Assert.All(actualRows, row => Assert.StartsWith("member_row_", row.MemberRowId));
        Assert.NotEqual(actualRows[0].MemberRowId, actualRows[1].MemberRowId);
        oldMembers.SetSheetRows(MemberData.MasterSheet, ExpectedRows(actualRows));
        SemanticProjectionWriter.AssertEqual(MemberStateProjection.Project(oldMembers),
            MemberStateProjection.Project(members), "master import members");
        AssertUnchangedOutsideMembers(before, WholeTenderToolStateProjection.Project(state, registry));
        AssertImportedLineage(oldLineage, members.Lineage!, oldEvents, actualRows, replacedRows);
        await AssertPersistenceAndTransfers(state, registry);
    }

    [Fact]
    public async Task ConfirmationRefusalEmptyAndMalformedInputLeaveWholeStateAndRecoveryUntouched()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = NewState(registry);
        var importer = new MasterCensusImporter(state);
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var persistence = new StatePersistence(registry);
        var repository = new SqliteAutosaveRepository(database, persistence, database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var before = WholeTenderToolStateProjection.Project(state, registry);
        Assert.True(importer.Import(Encoding.UTF8.GetBytes(Csv), "synthetic.csv", false).RequiresConfirmation);
        Assert.False(importer.Import(Encoding.UTF8.GetBytes("Member Name\n\n"), "empty.csv", true).Imported);
        Assert.Throws<CensusCsvError>(() => importer.Import(Encoding.UTF8.GetBytes("Member Name\nBad\0value\n"), "bad.csv", true));
        SemanticProjectionWriter.AssertEqual(before, WholeTenderToolStateProjection.Project(state, registry), "rejected master imports");
        var recovered = new AppState(registry);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        SemanticProjectionWriter.AssertEqual(before, WholeTenderToolStateProjection.Project(recovered, registry), "previous recovery after rejected imports");
        await recovery.ReleaseAsync();
        Assert.True(importer.Import(Encoding.UTF8.GetBytes(Csv), "synthetic.csv", true).Imported);
        before = WholeTenderToolStateProjection.Project(state, registry);
        var refused = importer.Import(Encoding.UTF8.GetBytes(Csv), "again.csv", true);
        Assert.False(refused.Imported);
        Assert.Contains("replacement was refused", refused.Message);
        SemanticProjectionWriter.AssertEqual(before, WholeTenderToolStateProjection.Project(state, registry), "captured initial refusal");
        await AssertPersistenceAndTransfers(state, registry);
    }

    private static AppState NewState(ProductRegistry registry)
    {
        var state = WholeStateProjectionTests.CreateState(registry, false);
        state.SetActive(1);
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet,
        [
            new MemberRow { Name = "Stale A", MemberId = "old-a", GlaCat = 1000 },
            new MemberRow { Name = "Stale B", MemberId = "old-b", FcCat = 1001 }
        ]);
        return state;
    }

    private static MemberRow[] ExpectedRows(IReadOnlyList<MemberRow> actual) =>
    [
        new()
        {
            Name = "Alice", MemberId = "A1", Gender = "F", Dob = "02/01/1990", Salary = 1250.5,
            Status = "A", GlaCat = 1000, FcCat = 1001, GipCat = 1000, TipCat = 1001,
            MaritalStatus = "M", DobFlag = "Allow", SalFlag = "Investigate",
            MemberRowId = actual[0].MemberRowId, SourceRowNumber = 2, RowOrigin = MemberLineage.RowOriginCsvImport
        },
        new()
        {
            Name = "Bob", MemberId = "B2", Gender = "M", Dob = "04/03/1985", Salary = 2000,
            Status = "A", GlaCat = 1001, FcCat = 1000, GipCat = 1001, TipCat = 1000,
            MaritalStatus = "S", DobFlag = "Investigate", SalFlag = "Allow",
            MemberRowId = actual[1].MemberRowId, SourceRowNumber = 3, RowOrigin = MemberLineage.RowOriginCsvImport
        }
    ];

    private static void AssertUnchangedOutsideMembers(
        IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after)
    {
        const string prefix = "AppState.Quotes[1].Members.";
        SemanticProjectionWriter.AssertEqual(
            before.Where(pair => !pair.Key.StartsWith(prefix, StringComparison.Ordinal)).ToDictionary(),
            after.Where(pair => !pair.Key.StartsWith(prefix, StringComparison.Ordinal)).ToDictionary(),
            "master import non-member state");
    }

    private static void AssertImportedLineage(
        QuoteLineage original, QuoteLineage actual, JsonNode?[] oldEvents, IReadOnlyList<MemberRow> rows,
        int replacedRows)
    {
        Assert.Equal(original.SourceDatasetId, actual.SourceDatasetId);
        Assert.Equal(original.QuoteDatasetId, actual.QuoteDatasetId);
        Assert.Equal(original.SchemaVersion, actual.SchemaVersion);
        Assert.Equal(original.DerivedFromDatasetId, actual.DerivedFromDatasetId);
        Assert.Equal(original.LineageStatus, actual.LineageStatus);
        Assert.Equal(original.CreatedAt, actual.CreatedAt);
        Assert.True(JsonNode.DeepEquals(original.FinalSnapshot, actual.FinalSnapshot));
        Assert.Equal(oldEvents.Length + 1, actual.Changes.Count);
        for (var index = 0; index < oldEvents.Length; index++)
            Assert.True(JsonNode.DeepEquals(oldEvents[index], actual.Changes[index]));
        var ev = actual.Changes[^1];
        Assert.StartsWith("event_", ev["event_id"]!.GetValue<string>());
        Assert.True(DateTimeOffset.TryParse(ev["changed_at"]!.GetValue<string>(), out _));
        var expected = new SemanticProjectionWriter();
        expected.AddNode("import event", ExpectedImportEvent(actual, ev, rows, replacedRows));
        var projected = new SemanticProjectionWriter();
        projected.AddNode("import event", ev);
        SemanticProjectionWriter.AssertEqual(expected.Values, projected.Values, "master import lineage event");
        Assert.Equal(2, actual.InitialSnapshot!["initial_row_count"]!.GetValue<int>());
        Assert.Equal("synthetic.csv", actual.InitialSnapshot["source_name"]!.GetValue<string>());
        Assert.Equal("csv", actual.InitialSnapshot["source_type"]!.GetValue<string>());
        var expectedRows = ExpectedRows(rows).Select(row =>
            JsonSerializer.Deserialize<MemberLineageRow>(JsonSerializer.Serialize(row))!);
        Assert.Equal(MemberLineage.HashMemberRows(expectedRows),
            actual.InitialSnapshot["initial_hash"]!.GetValue<string>());
        Assert.True(MemberLineage.VerifyInitialSnapshot(actual));
        Assert.True(MemberLineage.VerifyChangeEvents(actual));
    }

    private static JsonObject ExpectedImportEvent(
        QuoteLineage lineage, JsonObject generated, IReadOnlyList<MemberRow> rows, int replacedRows) =>
        new()
        {
            ["event_id"] = generated["event_id"]!.DeepClone(),
            ["schema_version"] = MemberLineage.LineageSchemaVersion,
            ["quote_dataset_id"] = lineage.QuoteDatasetId, ["source_dataset_id"] = lineage.SourceDatasetId,
            ["sheet_name"] = MemberData.MasterSheet, ["member_row_id"] = null, ["field_name"] = null,
            ["operation"] = MemberLineage.OperationSheetImported, ["previous_value"] = null,
            ["suggested_value"] = null, ["final_value"] = null, ["decision"] = null,
            ["change_source"] = "structural", ["suggestion_source"] = null, ["rule_version"] = null,
            ["model_version"] = null, ["confidence"] = null, ["changed_at"] = generated["changed_at"]!.DeepClone(),
            ["metadata"] = new JsonObject
            {
                ["row_origin"] = null, ["source_sheet"] = null, ["source_quote_dataset_id"] = null,
                ["affected_member_row_ids"] = new JsonArray(rows.Select(row => (JsonNode?)JsonValue.Create(row.MemberRowId)).ToArray()),
                ["source_name"] = "synthetic.csv", ["source_type"] = "csv", ["imported_row_count"] = 2,
                ["replaced_row_count"] = replacedRows
            }
        };

    private static async Task AssertPersistenceAndTransfers(AppState state, ProductRegistry registry)
    {
        var persistence = new StatePersistence(registry);
        var bytes = await persistence.SaveStateBytesAsync(state);
        var expected = WholeTenderToolStateProjection.Project(state, registry);
        var restored = await persistence.LoadStateBytesAsync(bytes);
        SemanticProjectionWriter.AssertEqual(expected, WholeTenderToolStateProjection.Project(restored, registry), "master save");
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(database, persistence, database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState(registry);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        SemanticProjectionWriter.AssertEqual(expected, WholeTenderToolStateProjection.Project(recovered, registry), "master recovery");
        await recovery.ReleaseAsync();
        AssertTransfers(state, registry);
    }

    private static void AssertTransfers(AppState state, ProductRegistry registry)
    {
        var before = WholeTenderToolStateProjection.Project(state, registry);
        var empty = WholeTenderToolStateProjection.Project(new AppState(registry), registry);
        var sourceLineage = state.Quotes[1].Members.Lineage;
        var service = new QuoteService(state);
        Assert.True(service.TryDuplicateActiveQuote().Succeeded);
        var expected = WholeTransferProjection.Expected(before, empty, 1, 1, sourceLineage, state.ActiveQuote);
        SemanticProjectionWriter.AssertEqual(expected, WholeTenderToolStateProjection.Project(state, registry), "import copy");
        for (int? benefit = null; benefit is null or 0 or 1; benefit = benefit is null ? 0 : benefit + 1)
        {
            state.SetActive(1);
            before = WholeTenderToolStateProjection.Project(state, registry);
            Assert.True(service.TryAddPortedQuote(benefit, 1).Succeeded);
            expected = WholeTransferProjection.Expected(before, empty, benefit, 1, sourceLineage, state.ActiveQuote);
            SemanticProjectionWriter.AssertEqual(expected, WholeTenderToolStateProjection.Project(state, registry), "import member port");
        }
    }
}
