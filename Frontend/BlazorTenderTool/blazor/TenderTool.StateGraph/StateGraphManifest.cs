#nullable enable

using System.Text;
using TenderTool.Domain.Products;

namespace TenderTool.StateGraph;

public static class StateGraphManifest
{
    public static string Render(IReadOnlyList<StateGraphNode> nodes, ProductRegistry registry)
    {
        var canonical = CanonicalAliasGraph.Create(nodes);
        var text = new StringBuilder();
        text.AppendLine("# Tender Tool reachable state graph (discovery, not closure)");
        text.AppendLine();
        text.AppendLine("Regenerate from the Tender Tool repository root: use `dotnet run --project dotnet\\TenderTool.StateGraph -- Tender_Tool_Reachable_State_Manifest.md` for standalone checkouts or `dotnet run --project blazor\\TenderTool.StateGraph -- Tender_Tool_Reachable_State_Manifest.md` for imported layouts.");
        text.AppendLine("Roots are derived from both production StatePersistence save entry points. Instance properties and fields are discovered recursively, including private collections; backing fields are omitted only when represented by a discovered property. Interface implementations are candidates found in the Domain assembly, not proof of production reachability.");
        text.AppendLine("Every row remains unclassified: discovery is not evidence that a member is persisted, editable, or independently mapped. JSON, registry dependencies, external objects, cycles, and non-Domain implementations require separate inspection.");
        text.AppendLine();
        text.AppendLine("Proven quote-view and active Scheme descendants are canonicalized to `AppState.Quotes[]`; their root alias members are retained. Other possible aliases, key semantics, and opaque boundaries remain unresolved.");
        text.AppendLine($"Raw discovery paths: {nodes.Count}. Partially canonicalized structural paths: {canonical.Count}. All remain unclassified. Neither total is a count of unique meaningful state paths.");
        text.AppendLine();
        text.AppendLine("| Path | Declaring type | Member | Value type | Shape | Persistence | Copy | Port | Evidence |");
        text.AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var node in canonical)
            text.AppendLine($"| `{node.Path}` | `{node.DeclaringType}` | `{node.Member}` | `{node.ValueType}` | {node.Shape} | Unclassified | Unclassified | Unclassified | Discovery only |");
        text.AppendLine();
        text.AppendLine("## Production registry discovery");
        text.AppendLine();
        text.AppendLine("Registry and FieldSpec discovery is not evidence that these values round-trip. Rows include each registered variant; a product without variants has one default row. `FieldSpec.Editable` controls free-entry choices, not whether a field is user-editable, so all variant fields are listed.");
        text.AppendLine();
        text.AppendLine("| Product | Variant | Category implementation | Field keys | Disposition |");
        text.AppendLine("|---|---|---|---|---|");
        foreach (var product in registry.Products)
        {
            var variants = product.Variants.Count == 0
                ? new string?[] { null }
                : product.Variants.Select(variant => (string?)variant.Key);
            foreach (var variant in variants)
            {
                var fields = product.FieldsFor(variant).Select(field => Escape(field.Key));
                text.AppendLine($"| `{Escape(product.Code)}` | `{Escape(variant ?? "(default)")}` | `{product.NewFor(variant).GetType().FullName}` | {string.Join(", ", fields.Select(field => $"`{field}`"))} | Unclassified |");
            }
        }
        return text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string Escape(string value) =>
        value.Replace("|", "&#124;", StringComparison.Ordinal).Replace("`", "&#96;", StringComparison.Ordinal);
}
