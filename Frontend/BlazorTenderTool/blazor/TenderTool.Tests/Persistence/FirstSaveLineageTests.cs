#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class FirstSaveLineageTests
{
    [Fact]
    public async Task FirstSaveCreatesFinalSnapshotWithoutChangingExistingLineageOrMembers()
    {
        var state = NewState();
        var source = state.ActiveQuote;
        var lineage = MemberLineage.NewQuoteLineage("synthetic-source", "synthetic-quote");
        source.Members.Lineage = lineage;
        MemberLineage.CaptureInitialSnapshot(lineage, [LineageRow()], "synthetic.csv");
        for (var index = 0; index < 2; index++)
            MemberLineage.AppendChangeEvent(lineage, "Member Data", "row-1", "comment",
                JsonValue.Create($"old-{index}"), JsonValue.Create($"new-{index}"));
        var membersBefore = MemberStateProjection.Project(source.Members);
        var before = WithoutFinal(LineageStateProjection.Project(lineage));
        Assert.Null(lineage.FinalSnapshot);

        var persistence = new StatePersistence();
        var firstBytes = await persistence.SaveStateBytesAsync(state);
        SemanticProjectionWriter.AssertEqual(membersBefore, MemberStateProjection.Project(source.Members), "first save members");
        SemanticProjectionWriter.AssertEqual(before, WithoutFinal(LineageStateProjection.Project(lineage)), "first save lineage");
        AssertFinal(lineage);
        var first = LineageStateProjection.Project(lineage, true);
        var loaded = await persistence.LoadStateBytesAsync(firstBytes);
        SemanticProjectionWriter.AssertEqual(LineageStateProjection.Project(lineage),
            LineageStateProjection.Project(loaded.ActiveQuote.Members.Lineage), "first reload lineage");
        SemanticProjectionWriter.AssertEqual(membersBefore, MemberStateProjection.Project(loaded.ActiveQuote.Members), "first reload members");

        var secondBytes = await persistence.SaveStateBytesAsync(state);
        AssertFinal(lineage);
        SemanticProjectionWriter.AssertEqual(first, LineageStateProjection.Project(lineage, true), "second save lineage");
        var second = await persistence.LoadStateBytesAsync(secondBytes);
        SemanticProjectionWriter.AssertEqual(membersBefore, MemberStateProjection.Project(second.ActiveQuote.Members), "second reload members");
        SemanticProjectionWriter.AssertEqual(first, LineageStateProjection.Project(second.ActiveQuote.Members.Lineage, true), "second reload lineage");
        Assert.Equal(2, lineage.Changes.Count);
        Assert.True(MemberLineage.VerifyInitialSnapshot(lineage));
        Assert.True(MemberLineage.VerifyChangeEvents(lineage));

        LineageProjectionTests.AssertBranch(lineage, state.DuplicateActiveQuote().Members.Lineage!, "copy after first save");
        state.SetActive(0);
        LineageProjectionTests.AssertBranch(lineage, state.AddQuotePorted(null, source).Members.Lineage!, "port after first save");
    }

    [Fact]
    public async Task FirstSaveCreatesNewIdentityAndFinalWithoutInventingInitialSnapshot()
    {
        var state = NewState();
        var before = MemberStateProjection.Project(state.ActiveQuote.Members);
        Assert.Null(state.ActiveQuote.Members.Lineage);
        var persistence = new StatePersistence();
        var bytes = await persistence.SaveStateBytesAsync(state);
        var lineage = state.ActiveQuote.Members.Lineage!;
        Assert.NotEmpty(lineage.SourceDatasetId);
        Assert.NotEmpty(lineage.QuoteDatasetId);
        Assert.True(DateTimeOffset.TryParse(lineage.CreatedAt, out _));
        Assert.Null(lineage.DerivedFromDatasetId);
        Assert.Null(lineage.InitialSnapshot);
        Assert.Empty(lineage.Changes);
        AssertFinal(lineage);
        var restored = await persistence.LoadStateBytesAsync(bytes);
        SemanticProjectionWriter.AssertEqual(before, MemberStateProjection.Project(restored.ActiveQuote.Members), "first save new lineage members");
        SemanticProjectionWriter.AssertEqual(LineageStateProjection.Project(lineage),
            LineageStateProjection.Project(restored.ActiveQuote.Members.Lineage), "first save new lineage");
    }

    private static AppState NewState()
    {
        var state = new AppState();
        state.ActiveQuote.Members.SetSheetRows("Member Data",
            [new MemberRow { Name = "Synthetic", MemberRowId = "row-1", Salary = 123.5, RowOrigin = "manual_entry" }]);
        return state;
    }

    private static MemberLineageRow LineageRow() => new()
    {
        Name = "Synthetic", MemberRowId = "row-1", Salary = 123.5, RowOrigin = "manual_entry"
    };

    private static void AssertFinal(QuoteLineage lineage)
    {
        Assert.NotNull(lineage.FinalSnapshot);
        Assert.Equal("durable_save", lineage.FinalSnapshot!["capture_reason"]!.GetValue<string>());
        Assert.True(DateTimeOffset.TryParse(lineage.FinalSnapshot["captured_at"]!.GetValue<string>(), out _));
        var book = new Dictionary<string, IEnumerable<MemberLineageRow?>>
        {
            ["Member Data"] = new MemberLineageRow?[] { LineageRow() }
        };
        Assert.True(MemberLineage.VerifyFinalSnapshot(lineage, book));
    }

    private static IReadOnlyDictionary<string, string> WithoutFinal(IReadOnlyDictionary<string, string> values) =>
        values.Where(pair => !pair.Key.StartsWith("Quote.Members.Lineage[\"FinalSnapshot\"]", StringComparison.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
}
