#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class LineageProjectionTests
{
    [Fact]
    public async Task OrderedLineagePersistsAndBranchesThroughRealWorkflows()
    {
        var state = SemanticBranchFixtures.Create(1);
        var source = state.ActiveQuote;
        var lineage = MemberLineage.NewQuoteLineage("synthetic-source", "synthetic-quote");
        source.Members.Lineage = lineage;
        MemberLineage.CaptureInitialSnapshot(lineage, [new MemberLineageRow
        {
            Name = "Synthetic 0", MemberRowId = "row-0", Salary = 12345.625, RowOrigin = "manual_entry"
        }], "synthetic.csv");
        for (var index = 0; index < 3; index++)
            MemberLineage.AppendChangeEvent(lineage, "Synthetic sheet 0", "row-0", "comment",
                JsonValue.Create($"old-{index}"), JsonValue.Create($"new-{index}"),
                new MemberChangeEventOptions { EventMetadata = new JsonObject { ["sequence"] = index } });

        var persistence = new StatePersistence();
        var bytes = await persistence.SaveStateBytesAsync(state);
        var expected = LineageStateProjection.Project(lineage);
        var restored = await persistence.LoadStateBytesAsync(bytes);
        var restoredLineage = restored.ActiveQuote.Members.Lineage!;
        SemanticProjectionWriter.AssertEqual(expected, LineageStateProjection.Project(restoredLineage), "lineage save");
        Assert.True(MemberLineage.VerifyInitialSnapshot(restoredLineage));
        Assert.True(MemberLineage.VerifyChangeEvents(restoredLineage));

        await using var database = await AutosaveTestDatabase.CreateAsync();
        var session = new LocalAutosaveSession(state, database.CreateRepository());
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState();
        var recovery = new LocalAutosaveSession(recovered, database.CreateRepository());
        await recovery.RecoverAsync(saved);
        SemanticProjectionWriter.AssertEqual(LineageStateProjection.Project(lineage, true),
            LineageStateProjection.Project(recovered.ActiveQuote.Members.Lineage, true), "lineage recovery");
        Assert.True(MemberLineage.VerifyInitialSnapshot(recovered.ActiveQuote.Members.Lineage!));
        Assert.True(MemberLineage.VerifyChangeEvents(recovered.ActiveQuote.Members.Lineage!));
        await recovery.ReleaseAsync();

        AssertBranch(lineage, state.DuplicateActiveQuote().Members.Lineage!, "copy");
        state.SetActive(0);
        AssertBranch(lineage, state.AddQuotePorted(null, source).Members.Lineage!, "port");
    }

    internal static void AssertBranch(QuoteLineage source, QuoteLineage actual, string operation)
    {
        Assert.NotEmpty(actual.QuoteDatasetId);
        Assert.NotEqual(source.QuoteDatasetId, actual.QuoteDatasetId);
        Assert.True(DateTimeOffset.TryParse(actual.CreatedAt, out _));
        var expected = new QuoteLineage
        {
            SchemaVersion = MemberLineage.LineageSchemaVersion,
            SourceDatasetId = source.SourceDatasetId,
            QuoteDatasetId = actual.QuoteDatasetId,
            DerivedFromDatasetId = source.QuoteDatasetId,
            LineageStatus = "active",
            CreatedAt = actual.CreatedAt
        };
        SemanticProjectionWriter.AssertEqual(LineageStateProjection.Project(expected),
            LineageStateProjection.Project(actual), "lineage " + operation);
    }
}
