#nullable enable

using System.Text.Json;
using TenderTool.Domain.Core;

namespace TenderTool.Tests.Persistence;

internal static class LineageStateProjection
{
    public static IReadOnlyDictionary<string, string> Project(QuoteLineage? lineage, bool recapturedFinal = false)
    {
        var writer = new SemanticProjectionWriter();
        var node = JsonSerializer.SerializeToNode(lineage);
        if (recapturedFinal && node?["FinalSnapshot"] is System.Text.Json.Nodes.JsonObject final)
        {
            var captured = final["captured_at"]?.GetValue<string>();
            if (!DateTimeOffset.TryParse(captured, out _))
                throw new InvalidOperationException("Quote.Members.Lineage.FinalSnapshot.captured_at is invalid.");
            final.Remove("captured_at");
        }
        writer.AddNode("Quote.Members.Lineage", node);
        return writer.Values;
    }
}
