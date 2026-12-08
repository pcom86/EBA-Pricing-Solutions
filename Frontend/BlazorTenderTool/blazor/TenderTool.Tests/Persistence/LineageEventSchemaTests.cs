#nullable enable

using System.Reflection;
using System.Text.Json.Nodes;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class LineageEventSchemaTests
{
    private static readonly string[] EventFields =
    [
        "event_id", "schema_version", "quote_dataset_id", "source_dataset_id", "sheet_name",
        "member_row_id", "field_name", "operation", "previous_value", "suggested_value",
        "final_value", "decision", "change_source", "suggestion_source", "rule_version",
        "model_version", "confidence", "changed_at", "metadata"
    ];

    [Fact]
    public async Task ProductionEventsRetainFieldsOrderAndBranchDisposition()
    {
        var state = new AppState();
        var source = state.ActiveQuote;
        source.Members.SetSheetRows("Member Data", [new MemberRow
        {
            Name = "Synthetic", MemberRowId = "row-1", RowOrigin = "manual_entry", Salary = 123.5
        }]);
        var lineage = source.Members.Lineage = MemberLineage.NewQuoteLineage("source", "quote");
        MemberLineage.CaptureInitialSnapshot(lineage, [new MemberLineageRow
        {
            Name = "Synthetic", MemberRowId = "row-1", RowOrigin = "manual_entry", Salary = 123.5
        }], "synthetic.csv");
        AddEvents(lineage);
        AssertSchema(lineage);
        var beforeEvents = lineage.Changes.Select(change => change.DeepClone()).ToArray();

        var persistence = new StatePersistence();
        var bytes = await persistence.SaveStateBytesAsync(state);
        Assert.Equal(beforeEvents.Length, lineage.Changes.Count);
        for (var index = 0; index < beforeEvents.Length; index++)
            Assert.True(JsonNode.DeepEquals(beforeEvents[index], lineage.Changes[index]), $"First save changed event {index}.");
        var expected = LineageStateProjection.Project(lineage);
        var restored = await persistence.LoadStateBytesAsync(bytes);
        AssertLineage(expected, restored.ActiveQuote.Members.Lineage!, false);
        var expectedStable = LineageStateProjection.Project(lineage, true);
        var again = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        AssertLineage(expectedStable, again.ActiveQuote.Members.Lineage!, true);
        await AssertRecovery(state, lineage, persistence);
        AssertTransfers(state, source, lineage);
    }

    internal static void AddEvents(QuoteLineage lineage)
    {
        MemberLineage.AppendChangeEvent(lineage, "Member Data", "row-1", "comment",
            JsonValue.Create("before"), JsonValue.Create("after"),
            new MemberChangeEventOptions
            {
                SuggestedValue = JsonValue.Create("suggestion"), SuggestionSource = "synthetic",
                RuleVersion = "r1", ModelVersion = "m1", Confidence = 0.75,
                EventMetadata = new JsonObject { ["nested"] = new JsonArray(1, "x", null) }
            });
        MemberLineage.AppendSuggestionDecisionEvent(lineage, "Member Data", "row-1", "name",
            JsonValue.Create("old"), JsonValue.Create("suggested"), JsonValue.Create("final"),
            new SuggestionDecisionEventOptions
            {
                Decision = MemberLineage.DecisionEdited, SuggestionSource = "synthetic",
                RuleVersion = "r2", ModelVersion = "m2", Confidence = 0.5, Reason = "synthetic"
            });
        foreach (var operation in StructuralOperations())
            MemberLineage.AppendStructuralEvent(lineage, operation,
                sheetName: operation == MemberLineage.OperationMemberBookCopied ? null : "Member Data",
                memberRowId: operation is MemberLineage.OperationRowAdded or MemberLineage.OperationRowRemoved
                    or MemberLineage.OperationDuplicateRowRemoved ? "row-1" : null,
                rowOrigin: "manual_entry", sourceSheet: "Source",
                sourceQuoteDatasetId: "source-quote", affectedMemberRowIds: ["row-1"],
                metadata: new JsonObject { ["nested"] = new JsonArray(0, "value", null) });
    }

    private static string[] StructuralOperations() =>
    [
        MemberLineage.OperationRowAdded, MemberLineage.OperationRowRemoved,
        MemberLineage.OperationDuplicateRowRemoved, MemberLineage.OperationSheetCleared,
        MemberLineage.OperationSheetImported, MemberLineage.OperationSheetDerived,
        MemberLineage.OperationMemberBookCopied
    ];

    private static void AssertSchema(QuoteLineage lineage)
    {
        var operations = typeof(MemberLineage).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.Name.StartsWith("Operation", StringComparison.Ordinal))
            .Select(field => (string)field.GetRawConstantValue()!).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(operations, lineage.Changes.Select(item => item["operation"]!.GetValue<string>()).Order(StringComparer.Ordinal));
        foreach (var item in lineage.Changes)
        {
            Assert.Equal(EventFields.Order(StringComparer.Ordinal), item.Select(pair => pair.Key).Order(StringComparer.Ordinal));
            var operation = item["operation"]!.GetValue<string>();
            string[] metadata = operation switch
            {
                MemberLineage.OperationCellChange => ["nested"],
                MemberLineage.OperationSuggestionDecision => ["reason"],
                _ => ["row_origin", "source_sheet", "source_quote_dataset_id", "affected_member_row_ids", "nested"]
            };
            Assert.Equal(metadata.Order(StringComparer.Ordinal),
                item["metadata"]!.AsObject().Select(pair => pair.Key).Order(StringComparer.Ordinal));
        }
        Assert.True(MemberLineage.VerifyChangeEvents(lineage));
        Assert.True(MemberLineage.VerifyInitialSnapshot(lineage));
    }

    private static void AssertLineage(IReadOnlyDictionary<string, string> expected, QuoteLineage actual, bool recaptured)
    {
        SemanticProjectionWriter.AssertEqual(expected, LineageStateProjection.Project(actual, recaptured),
            "lineage complete event set");
        Assert.True(MemberLineage.VerifyInitialSnapshot(actual));
        Assert.True(MemberLineage.VerifyChangeEvents(actual));
        Assert.True(MemberLineage.VerifyFinalSnapshot(actual,
            new Dictionary<string, IEnumerable<MemberLineageRow?>>
            {
                ["Member Data"] = [new MemberLineageRow
                {
                    Name = "Synthetic", MemberRowId = "row-1", RowOrigin = "manual_entry", Salary = 123.5
                }]
            }));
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
        AssertLineage(LineageStateProjection.Project(lineage, true), recovered.ActiveQuote.Members.Lineage!, true);
        await recovery.ReleaseAsync();
    }

    private static void AssertTransfers(AppState state, TenderTool.Domain.Quotes.Quote source, QuoteLineage lineage)
    {
        LineageProjectionTests.AssertBranch(lineage, state.DuplicateActiveQuote().Members.Lineage!, "all events copy");
        foreach (var benefits in new[] { false, true })
        foreach (var members in new[] { false, true })
        {
            state.SetActive(0);
            var port = state.AddQuotePorted(benefits ? source : null, members ? source : null);
            if (members) LineageProjectionTests.AssertBranch(lineage, port.Members.Lineage!, "all events port");
            else Assert.Null(port.Members.Lineage);
        }
    }
}
