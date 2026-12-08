#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Products;
using TenderTool.Domain.Validation;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;
using Xunit.Abstractions;

namespace TenderTool.Tests.Persistence;

public sealed class ProductMatrixRetentionTests(ITestOutputHelper output)
{
    [Fact]
    public async Task ConditionalValuesRemainStoredAfterTheirControlsAreDisabled()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var persistence = new StatePersistence(registry);
        var repository = new SqliteAutosaveRepository(database, persistence, database.Options, database.Clock);
        var count = 0;
        foreach (var product in registry.Products)
        {
            var variants = product.Variants.Count == 0
                ? new string?[] { null }
                : product.Variants.Select(variant => (string?)variant.Key);
            foreach (var variant in variants)
            foreach (var field in product.FieldsFor(variant).Where(field =>
                         field.EnabledWhen is not null || field.VisibleWhen is not null))
            for (var shape = 0; shape <= 2; shape++)
            {
                var key = $"{product.Code} | {variant ?? "(plain)"} | {field.Key} | {ProductMatrixFixture.Shape(shape)}";
                var (state, _) = ProductMatrixFixture.Create(registry, product, variant, field, shape);
                foreach (var item in state.Categories.Items.Take(Math.Max(1, shape)))
                {
                    var category = state.ActiveQuote.Benefit(product.Code, item.Id)!;
                    var before = ProductMatrixValueGenerator.Describe(category, field);
                    Assert.True(ProductMatrixValueGenerator.Disable(product, variant, field, category),
                        $"{key}: unable to disable the condition.");
                    Assert.Equal(before, ProductMatrixValueGenerator.Describe(category, field));
                    var errors = product.ValidateFields(category, 0)
                        .Where(issue => issue.Severity == ValidationSeverity.Error).ToArray();
                    Assert.True(errors.Length == 0,
                        $"{key}: invalid retained state: {string.Join("; ", errors.Select(issue => issue.Field))}");
                }
                await ProductMatrixRoundTripTests.VerifyPersistence(state, registry, persistence, repository, key + " retained");
                ProductMatrixRoundTripTests.VerifyTransfers(state, registry, key + " retained");
                count++;
                output.WriteLine($"PRODUCT_MATRIX_RETENTION {key}");
            }
        }
        output.WriteLine($"PRODUCT_MATRIX_RETENTION_COUNT {count}");
    }
}
