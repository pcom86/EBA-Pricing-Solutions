#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class PersistenceLineageClosureTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public async Task ContainerPreservesLineageMetadataSnapshotsAndOrderedEvents(int count)
    {
        var state = new AppState();
        var quote = state.ActiveQuote;
        quote.Members.SetSheetRows("Member Data", [new MemberRow
        {
            Name = "Synthetic", MemberRowId = "row-1", Salary = 123.5, RowOrigin = "csv_import"
        }]);
        var lineage = MemberLineage.NewQuoteLineage(
            "synthetic-source", "synthetic-quote", "synthetic-parent", "synthetic-status");
        quote.Members.Lineage = lineage;
        MemberLineage.CaptureInitialSnapshot(lineage, [new MemberLineageRow
        {
            Name = "Synthetic", MemberRowId = "row-1", Salary = 123.5, RowOrigin = "csv_import"
        }], "synthetic.csv");
        for (var index = 0; index < count; index++)
        {
            if (index == 2)
            {
                MemberLineage.AppendStructuralEvent(lineage, MemberLineage.OperationRowAdded,
                    sheetName: "Member Data", memberRowId: "row-2", rowOrigin: "manual_entry",
                    metadata: new JsonObject { ["sequence"] = index });
                continue;
            }
            MemberLineage.AppendChangeEvent(lineage, "Member Data", "row-1", "comment",
                JsonValue.Create($"old-{index}"), JsonValue.Create($"new-{index}"),
                new MemberChangeEventOptions
                {
                    SuggestedValue = JsonValue.Create($"suggested-{index}"),
                    SuggestionSource = "synthetic", RuleVersion = "r1", ModelVersion = "m1",
                    Confidence = 0.75, EventMetadata = new JsonObject { ["sequence"] = index }
                });
        }
        var persistence = new StatePersistence();
        var bytes = await persistence.SaveStateBytesAsync(state);
        var restored = await persistence.LoadStateBytesAsync(bytes);
        AssertLineage(lineage, restored.ActiveQuote.Members.Lineage!, count, recaptured: false);

        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = database.CreateRepository();
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState();
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        AssertLineage(lineage, recovered.ActiveQuote.Members.Lineage!, count, recaptured: true);
        await recovery.ReleaseAsync();
    }

    private static void AssertLineage(QuoteLineage lineage, QuoteLineage actual, int count, bool recaptured)
    {
        Assert.Equal(lineage.SchemaVersion, actual.SchemaVersion);
        Assert.Equal(lineage.SourceDatasetId, actual.SourceDatasetId);
        Assert.Equal(lineage.QuoteDatasetId, actual.QuoteDatasetId);
        Assert.Equal(lineage.DerivedFromDatasetId, actual.DerivedFromDatasetId);
        Assert.Equal(lineage.LineageStatus, actual.LineageStatus);
        Assert.Equal(lineage.CreatedAt, actual.CreatedAt);
        Assert.True(JsonNode.DeepEquals(lineage.InitialSnapshot, actual.InitialSnapshot));
        var expectedFinal = lineage.FinalSnapshot!.DeepClone().AsObject();
        var actualFinal = actual.FinalSnapshot!.DeepClone().AsObject();
        if (recaptured)
        {
            Assert.NotNull(actualFinal["captured_at"]);
            expectedFinal.Remove("captured_at");
            actualFinal.Remove("captured_at");
        }
        Assert.True(JsonNode.DeepEquals(expectedFinal, actualFinal));
        Assert.Equal(count, actual.Changes.Count);
        for (var index = 0; index < count; index++)
            Assert.True(JsonNode.DeepEquals(lineage.Changes[index], actual.Changes[index]),
                $"Lineage event {index} changed during recovery.");
        Assert.True(MemberLineage.VerifyInitialSnapshot(actual));
        Assert.True(MemberLineage.VerifyChangeEvents(actual));
    }

    [Fact]
    public async Task CopyAndPortBranchLineageWithoutCopyingSourceEvents()
    {
        var state = new AppState();
        var source = state.ActiveQuote;
        source.Members.SetSheetRows("Member Data", [new MemberRow { Name = "Synthetic", MemberRowId = "row-1" }]);
        var lineage = MemberLineage.NewQuoteLineage("synthetic-source", "synthetic-quote");
        source.Members.Lineage = lineage;
        MemberLineage.AppendChangeEvent(lineage, "Member Data", "row-1", "name",
            JsonValue.Create("Before"), JsonValue.Create("Synthetic"));

        var copy = state.DuplicateActiveQuote();
        var port = state.AddQuotePorted(source, source);
        AssertBranch(lineage, copy.Members.Lineage!);
        AssertBranch(lineage, port.Members.Lineage!);
        var persistence = new StatePersistence();
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        var original = restored.Quotes[0].Members.Lineage!;
        Assert.Single(original.Changes);
        AssertBranch(original, restored.Quotes[1].Members.Lineage!);
        AssertBranch(original, restored.Quotes[2].Members.Lineage!);
    }

    private static void AssertBranch(QuoteLineage source, QuoteLineage branch)
    {
        Assert.Equal(source.SourceDatasetId, branch.SourceDatasetId);
        Assert.Equal(source.QuoteDatasetId, branch.DerivedFromDatasetId);
        Assert.NotEqual(source.QuoteDatasetId, branch.QuoteDatasetId);
        Assert.Empty(branch.Changes);
        Assert.Null(branch.InitialSnapshot);
    }
}
