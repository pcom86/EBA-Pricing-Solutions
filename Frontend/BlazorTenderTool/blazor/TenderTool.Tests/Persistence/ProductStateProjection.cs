#nullable enable

using System.Text.Json;
using System.Text.Json.Nodes;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Tests.Persistence;

internal static class ProductStateProjection
{
    public static SortedDictionary<string, string> Project(Quote quote, ProductRegistry registry)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        AddJson(result, "Quote.SchemeCodes", JsonSerializer.SerializeToNode(quote.SchemeCodes));
        AddJson(result, "Quote.PreferredVariants", JsonSerializer.SerializeToNode(quote.PreferredVariants));
        AddJson(result, "Quote.Selection", JsonSerializer.SerializeToNode(quote.Selection?.State));
        AddJson(result, "Quote.AllocationKeys", JsonSerializer.SerializeToNode(
            quote.CategoryState.AllocatedProductCodes.Order(StringComparer.Ordinal)));
        foreach (var product in registry.Products)
        {
            var path = $"Quote.Products[{JsonSerializer.Serialize(product.Code)}]";
            var allocations = quote.CategoryState.AllocatedCategoriesFor(product.Code).Select(id => id.Value).Order();
            var locks = quote.CategoryState.LockedCategoriesFor(product.Code).Select(id => id.Value).Order();
            AddJson(result, path + ".Allocations", JsonSerializer.SerializeToNode(allocations));
            AddJson(result, path + ".Locks", JsonSerializer.SerializeToNode(locks));
        }
        foreach (var (code, categories) in quote.ProductBenefits.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var productPath = $"Quote.Products[{JsonSerializer.Serialize(code)}].Categories";
            result[productPath] = "object";
            foreach (var (category, value) in categories.OrderBy(pair => pair.Key.Value))
            {
                var path = $"{productPath}[{category.Value}]";
                result[path + ".$type"] = value.GetType().FullName!;
                AddJson(result, path, JsonSerializer.SerializeToNode(value, value.GetType()));
            }
        }
        return result;
    }

    private static void AddJson(IDictionary<string, string> result, string path, JsonNode? value)
    {
        switch (value)
        {
            case JsonObject obj:
                result[path] = "object";
                foreach (var (key, child) in obj.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    AddJson(result, path + "." + key, child);
                break;
            case JsonArray array:
                result[path] = $"array:{array.Count}";
                for (var index = 0; index < array.Count; index++)
                    AddJson(result, $"{path}[{index}]", array[index]);
                break;
            default:
                result[path] = value?.ToJsonString() ?? "null";
                break;
        }
    }
}
