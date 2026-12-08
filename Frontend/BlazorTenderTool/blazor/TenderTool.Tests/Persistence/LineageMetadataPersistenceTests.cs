#nullable enable

using System.Text.Json.Nodes;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Core;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class LineageMetadataPersistenceTests
{
    [Fact]
    public async Task OpenMetadataSurvivesPersistenceAndSourcePreservationOnTransfer()
    {
        var result = await MeasureMetadata();
        Assert.Empty(result.PersistencePaths);
        Assert.Empty(result.AutosavePaths);
    }

    internal static async Task<LineageMetadataEvidence> MeasureMetadata()
    {
        var state = new AppState();
        AddEvent(state, "source-a");
        state.AddQuote();
        AddEvent(state, "source-b");
        state.SetActive(0);
        var expected = Metadata(state).Select(value => value.DeepClone()).ToArray();
        var persistence = new StatePersistence();
        var saved = await persistence.SaveStateBytesAsync(state);
        var persistenceDifferences = CompareMetadata(expected, await persistence.LoadStateBytesAsync(saved));
        var autosaveDifferences = await MeasureRecovery(state, expected, persistence);
        AssertTransfers(state, expected);
        return new LineageMetadataEvidence(persistenceDifferences, autosaveDifferences);
    }

    private static void AddEvent(AppState state, string marker)
    {
        var lineage = state.ActiveQuote.Members.Lineage = MemberLineage.NewQuoteLineage();
        var metadata = JsonNode.Parse(
            """{"text":"placeholder","integer":123456789,"decimal":123.450,"flag":true,"empty":null,"nested":{"a":[1,false,null,{"b":"value"}]},"array":["entry",2.75,{"c":true}]}""")!.AsObject();
        metadata["text"] = marker;
        MemberLineage.AppendChangeEvent(lineage, "Member Data", "row-1", "name",
            JsonValue.Create("before"), JsonValue.Create("after"),
            new MemberChangeEventOptions { EventMetadata = metadata });
        MemberLineage.AppendStructuralEvent(lineage, MemberLineage.OperationRowAdded,
            sheetName: "Member Data", memberRowId: "row-1", metadata: metadata);
    }

    private static JsonNode[] Metadata(AppState state) => state.Quotes
        .SelectMany(quote => quote.Members.Lineage!.Changes.Select(item => item["metadata"]!)).ToArray();

    private static IReadOnlyList<string> CompareMetadata(JsonNode[] expected, AppState state)
    {
        var actual = Metadata(state);
        Assert.Equal(expected.Length, actual.Length);
        var differences = new List<string>();
        for (var index = 0; index < expected.Length; index++)
        {
            var before = new SemanticProjectionWriter();
            var after = new SemanticProjectionWriter();
            before.AddNode("metadata", expected[index]);
            after.AddNode("metadata", actual[index]);
            differences.AddRange(before.Values.Keys.Union(after.Values.Keys, StringComparer.Ordinal)
                .Where(path => !before.Values.TryGetValue(path, out var first)
                    || !after.Values.TryGetValue(path, out var second) || first != second)
                .Select(path => $"event[{index}].{path}"));
        }
        return differences;
    }

    private static async Task<IReadOnlyList<string>> MeasureRecovery(AppState state, JsonNode[] expected, StatePersistence persistence)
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
        var differences = CompareMetadata(expected, recovered);
        await recovery.ReleaseAsync();
        return differences;
    }

    private static void AssertTransfers(AppState state, JsonNode[] expected)
    {
        var service = new QuoteService(state);
        Assert.True(service.TryDuplicateActiveQuote().Succeeded);
        LineageProjectionTests.AssertBranch(state.Quotes[0].Members.Lineage!, state.ActiveQuote.Members.Lineage!, "metadata copy");
        state.RemoveQuote(2);
        Assert.Empty(CompareMetadata(expected, state));
        foreach (int? benefit in new int?[] { null, 0, 1 })
        foreach (int? member in new int?[] { null, 0, 1 })
        {
            state.SetActive(0);
            Assert.True(service.TryAddPortedQuote(benefit, member).Succeeded);
            var lineage = state.ActiveQuote.Members.Lineage;
            if (member is null) Assert.Null(lineage);
            else LineageProjectionTests.AssertBranch(state.Quotes[member.Value].Members.Lineage!, lineage!, $"metadata port {benefit}/{member}");
            state.RemoveQuote(2);
            Assert.Empty(CompareMetadata(expected, state));
        }
    }
}
