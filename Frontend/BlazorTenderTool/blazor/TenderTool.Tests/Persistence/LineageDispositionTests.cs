#nullable enable

using System.Reflection;
using System.Text.Json;
using TenderTool.Domain.Core;

namespace TenderTool.Tests.Persistence;

public sealed class LineageDispositionTests
{
    [Fact]
    public void EveryLineageProjectionFieldHasPersistenceAndTransferDisposition()
    {
        var contract = new Dictionary<string, (string Persistence, string Copy, string Port)>
        {
            [nameof(QuoteLineage.SchemaVersion)] = ("persisted", "regenerated", "regenerated"),
            [nameof(QuoteLineage.SourceDatasetId)] = ("persisted", "copied", "ported"),
            [nameof(QuoteLineage.QuoteDatasetId)] = ("generated/persisted", "regenerated", "regenerated"),
            [nameof(QuoteLineage.DerivedFromDatasetId)] = ("persisted", "regenerated", "regenerated"),
            [nameof(QuoteLineage.LineageStatus)] = ("persisted", "regenerated", "regenerated"),
            [nameof(QuoteLineage.CreatedAt)] = ("generated/persisted", "regenerated", "regenerated"),
            [nameof(QuoteLineage.InitialSnapshot)] = ("persisted", "excluded", "excluded"),
            [nameof(QuoteLineage.FinalSnapshot)] = ("generated/persisted", "excluded", "excluded"),
            [nameof(QuoteLineage.Changes)] = ("persisted/ordered", "excluded", "excluded")
        };
        var properties = typeof(QuoteLineage).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => property.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(properties, contract.Keys.Order(StringComparer.Ordinal));
        var lineage = MemberLineage.NewQuoteLineage("synthetic-source", "synthetic-quote");
        var projection = LineageStateProjection.Project(lineage);
        foreach (var name in properties)
        {
            var path = $"Quote.Members.Lineage[{JsonSerializer.Serialize(name)}]";
            Assert.True(projection.ContainsKey(path), $"Missing lineage projection contract: {path}");
            var disposition = contract[name];
            Assert.False(string.IsNullOrWhiteSpace(disposition.Persistence), path);
            Assert.False(string.IsNullOrWhiteSpace(disposition.Copy), path);
            Assert.False(string.IsNullOrWhiteSpace(disposition.Port), path);
        }
    }
}
