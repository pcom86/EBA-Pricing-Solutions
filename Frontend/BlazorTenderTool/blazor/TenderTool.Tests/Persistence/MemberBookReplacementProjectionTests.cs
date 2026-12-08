#nullable enable

using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Members;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class MemberBookReplacementProjectionTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public async Task WholeBookReplacementPreservesOtherStateAndSurvivesPersistence(int sourceIndex, int targetIndex)
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = WholeStateProjectionTests.CreateState(registry, false);
        state.SetActive(targetIndex);
        var source = state.Quotes[sourceIndex];
        var target = state.ActiveQuote;
        AssertPopulatedRows(source.Members.GetSheetRows("Synthetic sheet 0"));
        AssertPopulatedRows(source.Members.GetSheetRows("Synthetic sheet 1"));
        source.Members.SetSheetRows("Source-only sheet", [new MemberRow { Name = "Source only", MemberRowId = "source-only" }]);
        target.Members.SetSheetRows("Stale target sheet", [new MemberRow { Name = "Stale", MemberRowId = "stale" }]);
        var replacedRows = target.Members.MemberSheetNames.Sum(
            sheet => target.Members.GetSheetRows(sheet).Count(row => !row.IsBlank()));
        var before = WholeTenderToolStateProjection.Project(state, registry);
        var expectedLineage = JsonSerializer.SerializeToNode(target.Members.Lineage)!.AsObject();
        var oldEventCount = target.Members.Lineage!.Changes.Count;

        new MemberBookCopy(state).CopyFrom(sourceIndex);

        var added = target.Members.Lineage!.Changes[oldEventCount];
        AddExpectedEvent(expectedLineage, added, source.Name, source.Members.Lineage!.QuoteDatasetId, replacedRows);
        var expected = ExpectedReplacement(before, sourceIndex, targetIndex, expectedLineage);
        SemanticProjectionWriter.AssertEqual(expected, WholeTenderToolStateProjection.Project(state, registry), "member replacement");
        Assert.DoesNotContain("Stale target sheet", target.Members.MemberSheetNames);
        Assert.Contains("Source-only sheet", target.Members.MemberSheetNames);
        await AssertPersistence(state, registry, targetIndex);
    }

    private static void AssertPopulatedRows(IReadOnlyList<MemberRow> rows)
    {
        Assert.Equal(2, rows.Count);
        foreach (var row in rows)
        foreach (var property in MemberStateProjection.MemberProperties())
        {
            var value = property.GetValue(row);
            Assert.NotNull(value);
            if (value is string text) Assert.False(string.IsNullOrWhiteSpace(text), property.Name);
        }
    }

    private static void AddExpectedEvent(
        JsonObject lineage, JsonObject added, string sourceName, string sourceId, int replacedRows)
    {
        var id = added["event_id"]!.GetValue<string>();
        var timestamp = added["changed_at"]!.GetValue<string>();
        Assert.StartsWith("event_", id);
        Assert.True(DateTimeOffset.TryParse(timestamp, out _));
        var expected = new JsonObject
        {
            ["event_id"] = id, ["schema_version"] = MemberLineage.LineageSchemaVersion,
            ["quote_dataset_id"] = lineage["QuoteDatasetId"]!.DeepClone(),
            ["source_dataset_id"] = lineage["SourceDatasetId"]!.DeepClone(),
            ["sheet_name"] = null, ["member_row_id"] = null, ["field_name"] = null,
            ["operation"] = "member_book_copied", ["previous_value"] = null,
            ["suggested_value"] = null, ["final_value"] = null, ["decision"] = null,
            ["change_source"] = "structural", ["suggestion_source"] = null, ["rule_version"] = null,
            ["model_version"] = null, ["confidence"] = null, ["changed_at"] = timestamp,
            ["metadata"] = new JsonObject
            {
                ["row_origin"] = null, ["source_sheet"] = null, ["source_quote_dataset_id"] = sourceId,
                ["affected_member_row_ids"] = new JsonArray(), ["source_quote_name"] = sourceName,
                ["destination_quote_dataset_id"] = lineage["QuoteDatasetId"]!.DeepClone(),
                ["replaced_row_count"] = replacedRows
            }
        };
        lineage["Changes"]!.AsArray().Add(expected);
    }

    private static IReadOnlyDictionary<string, string> ExpectedReplacement(
        IReadOnlyDictionary<string, string> before, int sourceIndex, int targetIndex, JsonObject lineage)
    {
        var source = $"AppState.Quotes[{sourceIndex}].Members.";
        var target = $"AppState.Quotes[{targetIndex}].Members.";
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in before) result.Add(key, value);
        foreach (var key in result.Keys.Where(key => key.StartsWith(target, StringComparison.Ordinal)).ToArray())
            result.Remove(key);
        foreach (var (key, value) in before.Where(pair => pair.Key.StartsWith(source, StringComparison.Ordinal)
                     && !pair.Key.StartsWith(source + "Lineage", StringComparison.Ordinal)))
            result.Add(target + key[source.Length..], value);
        var writer = new SemanticProjectionWriter();
        writer.AddNode(target + "Lineage", lineage);
        foreach (var (key, value) in writer.Values) result.Add(key, value);
        return result;
    }

    private static async Task AssertPersistence(AppState state, ProductRegistry registry, int targetIndex)
    {
        var persistence = new StatePersistence(registry);
        var expectedMembers = MemberStateProjection.Project(state.Quotes[targetIndex].Members);
        var bytes = await persistence.SaveStateBytesAsync(state);
        var expected = WholeTenderToolStateProjection.Project(state, registry);
        var restored = await persistence.LoadStateBytesAsync(bytes);
        SemanticProjectionWriter.AssertEqual(expectedMembers, MemberStateProjection.Project(restored.Quotes[targetIndex].Members), "replacement members save");
        SemanticProjectionWriter.AssertEqual(expected, WholeTenderToolStateProjection.Project(restored, registry), "replacement whole save");

        await using var database = await AutosaveTestDatabase.CreateAsync();
        var repository = new SqliteAutosaveRepository(database, persistence, database.Options, database.Clock);
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState(registry);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        SemanticProjectionWriter.AssertEqual(expectedMembers, MemberStateProjection.Project(recovered.Quotes[targetIndex].Members), "replacement members recovery");
        SemanticProjectionWriter.AssertEqual(expected, WholeTenderToolStateProjection.Project(recovered, registry), "replacement whole recovery");
        await recovery.ReleaseAsync();
    }
}
