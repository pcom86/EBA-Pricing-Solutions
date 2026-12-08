#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Products;

namespace TenderTool.Tests.Persistence;

internal static class WholeTenderToolStateProjection
{
    public static IReadOnlyDictionary<string, string> Project(AppState state, ProductRegistry products)
    {
        var writer = new SemanticProjectionWriter();
        writer.Add("AppState.ActiveIndex", state.ActiveIndex, typeof(int));
        writer.Add("AppState.Categories", state.Categories.Items, state.Categories.Items.GetType());
        writer.AddBranch("", SummaryStateProjection.Project(state));
        writer.AddLiteral("AppState.Quotes", $"array:{state.Quotes.Count}");
        for (var index = 0; index < state.Quotes.Count; index++)
        {
            var quote = state.Quotes[index];
            var prefix = $"AppState.Quotes[{index}].";
            writer.Add(prefix + "Name", quote.Name, typeof(string));
            writer.Add(prefix + "Scheme", quote.Scheme, quote.Scheme.GetType());
            AddQuote(writer, prefix, ProductStateProjection.Project(quote, products));
            AddQuote(writer, prefix, BenefitStateProjection.Project(quote));
            AddQuote(writer, prefix, MemberStateProjection.Project(quote.Members));
            AddQuote(writer, prefix, LineageStateProjection.Project(quote.Members.Lineage, true));
        }
        return writer.Values;
    }

    private static void AddQuote(
        SemanticProjectionWriter writer, string prefix, IReadOnlyDictionary<string, string> projection)
    {
        foreach (var (path, value) in projection)
        {
            const string root = "Quote.";
            if (!path.StartsWith(root, StringComparison.Ordinal))
                throw new InvalidOperationException($"Unexpected quote projection path: {path}.");
            writer.AddLiteral(prefix + path[root.Length..], value);
        }
    }
}
