#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Products;
using TenderTool.StateGraph;
using TenderTool.Tests.Progress;
using Xunit.Abstractions;

namespace TenderTool.Tests.Persistence;

public sealed class ReachableProductGraphTests(ITestOutputHelper output)
{
    [Fact]
    public async Task EveryRegisteredProductAndVariantHasADiscoveredCategoryImplementation()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        output.WriteLine($"Products: {registry.Products.Count}; registered variants: {registry.Products.Sum(product => product.Variants.Count)}.");
        var paths = ReachableStateGraph.DiscoverPersistenceRoot().Select(node => node.Path)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var product in registry.Products)
        {
            var variants = product.Variants.Count == 0
                ? new string?[] { null }
                : product.Variants.Select(variant => (string?)variant.Key);
            foreach (var variant in variants)
            {
                var category = product.NewFor(variant);
                var path = $"AppState.Quotes[].ProductBenefits[value][value]<{category.GetType().Name}>";
                Assert.True(paths.Contains(path),
                    $"No graph implementation for product '{product.Code}', variant '{variant}': {path}");
                foreach (var field in product.FieldsFor(variant))
                    Assert.True(category.HasField(field.Key),
                        $"Product '{product.Code}', variant '{variant}' cannot expose field '{field.Key}'.");
            }
        }
    }
}
