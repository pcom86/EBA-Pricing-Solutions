#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;
using Xunit.Abstractions;

namespace TenderTool.Tests.Persistence;

public sealed class ProductMatrixDiscoveryTests(ITestOutputHelper output)
{
    [Fact]
    public async Task EveryFieldShapeBuildsAValidRetainedOrAllocatedCategory()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection().AddLocalProducts(references).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        foreach (var product in registry.Products)
        {
            var variants = product.Variants.Count == 0
                ? new string?[] { null }
                : product.Variants.Select(variant => (string?)variant.Key);
            foreach (var variant in variants)
            foreach (var field in product.GridRows(variant))
            for (var shape = 0; shape <= 2; shape++)
                ProductMatrixFixture.Create(registry, product, variant, field, shape);
        }
    }

    [Fact]
    public async Task DiscoverRegisteredProductFieldMatrix()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection().AddLocalProducts(references).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        Assert.Equal(15, registry.Products.Count);
        Assert.Equal(6, registry.Products.Sum(product => product.Variants.Count));
        var failures = new List<string>();
        var total = 0;
        foreach (var product in registry.Products)
        {
            var variants = product.Variants.Count == 0
                ? new string?[] { null }
                : product.Variants.Select(variant => (string?)variant.Key);
            foreach (var variant in variants)
            {
                var category = product.NewFor(variant);
                var invalid = product.ValidateFields(category, 0)
                    .Where(issue => issue.Severity == TenderTool.Domain.Validation.ValidationSeverity.Error)
                    .Select(issue => issue.Field).ToArray();
                if (invalid.Length > 0) output.WriteLine($"DEFAULT ERRORS {product.Code} | {variant ?? "(plain)"}: {string.Join(",", invalid)}");
                foreach (var field in product.GridRows(variant))
                {
                    var records = references.Fields.Where(row => row.ProductCode == product.Code && row.FieldKey == field.Key);
                    var metadata = string.Join(";", records.Select(row => $"{row.Min}:{row.Max}:{row.EnabledWhen}:{row.OptionGroup}"));
                    output.WriteLine($"{product.Code} | {variant ?? "(plain)"} | {field.Key} | {field.Kind}/{field.NumType} | enabled={field.IsEnabled(category)} | visible={field.IsRevealed(category)} | editable={field.Editable} | options={string.Join(",", field.Choices ?? [])} | ref={metadata}");
                    foreach (var shape in new[] { "Zero", "OneCategory", "TwoCategories" })
                    {
                        total++;
                        var fresh = product.NewFor(variant);
                        if (!ProductMatrixValueGenerator.Populate(product, variant, field, fresh, out var reason))
                            failures.Add($"{product.Code} | {variant ?? "(plain)"} | {field.Key} | {shape}: {reason}");
                    }
                }
            }
        }
        output.WriteLine($"Expected: {total}; value-generation failures: {failures.Count}");
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }
}
