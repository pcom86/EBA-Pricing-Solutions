#nullable enable

using System.Text;
using System.Text.Json.Nodes;
using TenderTool.Application.Import;
using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Tests.Rules;

namespace TenderTool.Tests.Persistence;

public sealed class LineageApplicationProducerTests
{
    [Fact]
    public async Task ProductionMemberWorkflowsEmitAndPreserveTheirPayloads()
    {
        var state = CreateEvents();
        var lineage = state.ActiveQuote.Members.Lineage!;
        AssertContracts(lineage);
        var before = lineage.Changes.Select(item => item.DeepClone()).ToArray();
        var persistence = new StatePersistence();
        var first = await persistence.SaveStateBytesAsync(state);
        Assert.Equal(before.Length, lineage.Changes.Count);
        for (var index = 0; index < before.Length; index++)
            Assert.True(JsonNode.DeepEquals(before[index], lineage.Changes[index]), $"First save changed event {index}.");
        var restored = await persistence.LoadStateBytesAsync(first);
        AssertLineage(lineage, restored.ActiveQuote.Members.Lineage!, false, "save/load");
        var second = await persistence.SaveStateBytesAsync(state);
        AssertLineage(lineage, (await persistence.LoadStateBytesAsync(second)).ActiveQuote.Members.Lineage!, true, "resave");
        await AssertRecovery(state, lineage, persistence);
        AssertTransfers(state, lineage);
    }

    [Fact]
    public async Task CensusReplacementRetainsCompleteExistingEventSet()
    {
        var state = CreateEvents();
        var lineage = state.ActiveQuote.Members.Lineage!;
        lineage.InitialSnapshot = null;
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [new MemberRow { Name = "Stale" }]);
        var members = MemberStateProjection.Project(state.ActiveQuote.Members);
        var before = LineageStateProjection.Project(lineage);
        var events = lineage.Changes.Select(item => item.DeepClone()).ToArray();
        var importer = new MasterCensusImporter(state);
        var csv = Encoding.UTF8.GetBytes("Member Name,ID number\nReplacement,A1\n");
        Assert.True(importer.Import(csv, "replacement.csv", false).RequiresConfirmation);
        Assert.Throws<CensusCsvError>(() => importer.Import(
            Encoding.UTF8.GetBytes("Member Name\nBad\0value\n"), "bad.csv", true));
        SemanticProjectionWriter.AssertEqual(members, MemberStateProjection.Project(state.ActiveQuote.Members), "census refusal members");
        SemanticProjectionWriter.AssertEqual(before, LineageStateProjection.Project(lineage), "census refusal lineage");
        Assert.True(importer.Import(csv, "replacement.csv", true).Imported);
        lineage = state.ActiveQuote.Members.Lineage!;
        Assert.Equal(events.Length + 1, lineage.Changes.Count);
        for (var index = 0; index < events.Length; index++)
            Assert.True(JsonNode.DeepEquals(events[index], lineage.Changes[index]), $"Census changed event {index}.");
        Assert.Equal(MemberLineage.OperationSheetImported, lineage.Changes[^1]["operation"]!.GetValue<string>());
        Assert.True(MemberLineage.VerifyChangeEvents(lineage));
        Assert.True(MemberLineage.VerifyInitialSnapshot(lineage));
        var persistence = new StatePersistence();
        var bytes = await persistence.SaveStateBytesAsync(state);
        AssertLineage(lineage, (await persistence.LoadStateBytesAsync(bytes)).ActiveQuote.Members.Lineage!, false, "census save");
        await AssertRecovery(state, lineage, persistence);
        AssertTransfers(state, lineage);
    }

    internal static AppState CreateEvents()
    {
        var state = new AppState();
        state.Scheme = state.Scheme with
        {
            Details = state.Scheme.Details with { CalculationDate = new DateOnly(2026, 3, 1) }
        };
        const string csv = "Member Name,ID number,Gender,Status\n"
            + "First,8003010123087, m ,active\nSecond,8003010123087,F,A\n";
        Assert.True(new MasterCensusImporter(state).Import(Encoding.UTF8.GetBytes(csv), "synthetic.csv", false).Imported);
        var editor = new MemberSheetEditor(state);
        editor.AddRow(MemberData.MasterSheet);
        var column = editor.Columns(MemberData.MasterSheet).Select((item, index) => (item, index))
            .Single(pair => pair.item.Field == "name").index;
        editor.Edit(MemberData.MasterSheet, 2, column, "Added");
        editor.RemoveRow(MemberData.MasterSheet, 2);
        Assert.NotEmpty(new MemberSheetCopy(state).Copy(["GLA"]));
        var cleanup = new MemberCleanup(state, ChoiceReferenceFixture.MasterData(), editor);
        var (suggestions, duplicates) = cleanup.Preview(MemberData.MasterSheet);
        Assert.NotEmpty(suggestions);
        Assert.NotEmpty(duplicates);
        cleanup.Apply(MemberData.MasterSheet, suggestions, suggestions.Keys.ToArray(), [duplicates[0].Rows[1]]);
        cleanup.Clear(MemberData.MasterSheet);
        state.AddQuote();
        state.SetActive(0);
        new MemberBookCopy(state).CopyFrom(1);
        return state;
    }

    private static void AssertContracts(QuoteLineage lineage)
    {
        var expected = LineagePayloadContract.RequiredMetadata;
        var actual = lineage.Changes.Select(item => item["operation"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
        foreach (var item in lineage.Changes)
        {
            var operation = item["operation"]!.GetValue<string>();
            Assert.True(expected.TryGetValue(operation, out var keys), $"Unknown production operation: {operation}");
            Assert.Equal(LineagePayloadContract.EventFields.Order(StringComparer.Ordinal),
                item.Select(pair => pair.Key).Order(StringComparer.Ordinal));
            var missing = keys!.Except(item["metadata"]!.AsObject().Select(pair => pair.Key), StringComparer.Ordinal).ToArray();
            Assert.True(missing.Length == 0, $"{operation} missing required metadata: {string.Join(", ", missing)}");
            Assert.Equal(lineage.SourceDatasetId, item["source_dataset_id"]!.GetValue<string>());
            Assert.Equal(lineage.QuoteDatasetId, item["quote_dataset_id"]!.GetValue<string>());
            Assert.True(DateTimeOffset.TryParse(item["changed_at"]!.GetValue<string>(), out _));
        }
        Assert.True(MemberLineage.VerifyChangeEvents(lineage));
        Assert.True(MemberLineage.VerifyInitialSnapshot(lineage));
        var cell = Assert.Single(lineage.Changes, item => item["operation"]!.GetValue<string>() == MemberLineage.OperationCellChange);
        Assert.Equal("name", cell["field_name"]!.GetValue<string>());
        Assert.Equal("", cell["previous_value"]!.GetValue<string>());
        Assert.Equal("Added", cell["final_value"]!.GetValue<string>());
        var imported = Assert.Single(lineage.Changes, item => item["operation"]!.GetValue<string>() == MemberLineage.OperationSheetImported);
        Assert.Equal(2, imported["metadata"]!["imported_row_count"]!.GetValue<int>());
        var derived = Assert.Single(lineage.Changes, item => item["operation"]!.GetValue<string>() == MemberLineage.OperationSheetDerived);
        Assert.Equal(MemberData.MasterSheet, derived["metadata"]!["source_sheet"]!.GetValue<string>());
    }

    private static void AssertLineage(QuoteLineage expected, QuoteLineage actual, bool recaptured, string operation)
    {
        SemanticProjectionWriter.AssertEqual(LineageStateProjection.Project(expected, recaptured),
            LineageStateProjection.Project(actual, recaptured), "application producer " + operation);
        Assert.True(MemberLineage.VerifyChangeEvents(actual));
        Assert.True(MemberLineage.VerifyInitialSnapshot(actual));
    }

    private static async Task AssertRecovery(AppState state, QuoteLineage lineage, StatePersistence persistence)
    {
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(database, persistence, database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState();
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        AssertLineage(lineage, recovered.Quotes[0].Members.Lineage!, true, "recovery");
        await recovery.ReleaseAsync();
    }

    private static void AssertTransfers(AppState state, QuoteLineage lineage)
    {
        var service = new QuoteService(state);
        Assert.True(service.TryDuplicateActiveQuote().Succeeded);
        LineageProjectionTests.AssertBranch(lineage, state.ActiveQuote.Members.Lineage!, "producer copy");
        state.RemoveQuote(2);
        foreach (int? benefit in new int?[] { null, 0, 1 })
        foreach (int? member in new int?[] { null, 0, 1 })
        {
            state.SetActive(0);
            Assert.True(service.TryAddPortedQuote(benefit, member).Succeeded);
            var actual = state.ActiveQuote.Members.Lineage;
            if (member is null) Assert.Null(actual);
            else LineageProjectionTests.AssertBranch(state.Quotes[member.Value].Members.Lineage!, actual!, $"producer port {benefit}/{member}");
            state.RemoveQuote(2);
        }
    }
}
