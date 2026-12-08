#nullable enable

using TenderTool.Domain.Core;

namespace TenderTool.Tests.Persistence;

internal static class SummaryStateProjection
{
    public static IReadOnlyDictionary<string, string> Project(AppState state)
    {
        var writer = new SemanticProjectionWriter();
        writer.AddNode("AppState.Summary", state.Summary);
        return writer.Values;
    }
}
