#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class ProductVariantProjectionTests
{
    [Fact]
    public async Task ProjectionIdentifiesAnOmittedProductFieldByPath()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(registry);
        var category = state.AddCategory("Synthetic")!.Id;
        state.ActiveQuote.SetAllocated("GLA", category, true);
        Assert.IsType<GlaCategory>(state.ActiveQuote.Benefit("GLA", category)).BenefitMultiple = 2.75m;
        var persistence = new StatePersistence(registry);
        var document = persistence.SaveStateToDocument(state);
        document.Payload.Quotes[0].ProductCategories.Single().Fields.RemoveAll(field => field.Key == "benefit_multiple");
        var restored = persistence.LoadStateFromDocument(document);
        var original = ProductStateProjection.Project(state.ActiveQuote, registry);
        var changed = ProductStateProjection.Project(restored.ActiveQuote, registry);
        var path = $"Quote.Products[\"GLA\"].Categories[{category.Value}].BenefitMultiple";
        Assert.NotEqual(original[path], changed[path]);
    }

    [Fact]
    public async Task RegisteredVariantsAndAllocationShapesPreserveProductProjection()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var persistence = new StatePersistence(registry);
        var repository = new SqliteAutosaveRepository(database, persistence, database.Options, database.Clock);

        foreach (var product in registry.Products)
        {
            var variants = product.Variants.Count == 0
                ? new string?[] { null }
                : product.Variants.Select(variant => (string?)variant.Key);
            foreach (var variant in variants)
            for (var count = 0; count <= 2; count++)
                await CheckShape(registry, product, variant, count, persistence, repository);
        }
    }

    private static async Task CheckShape(ProductRegistry registry, Product product, string? variant, int count,
        StatePersistence persistence, SqliteAutosaveRepository repository)
    {
        var state = new AppState(registry);
        var source = state.ActiveQuote;
        source.SetVariant(product.Code, variant);
        for (var index = 0; index < count; index++)
        {
            var category = state.AddCategory($"Synthetic {index}")!.Id;
            source.SetAllocated(product.Code, category, true);
            source.SetLocked(product.Code, category, index == 1);
            var benefit = source.Benefit(product.Code, category)!;
            benefit.SetFieldValue(Product.NameSpec.Key, ProductFieldValue.FromText($"Synthetic {index}"));
            SetChoices(product, variant, benefit, index);
        }
        var expected = ProductStateProjection.Project(source, registry);
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        AssertProjection(expected, ProductStateProjection.Project(restored.ActiveQuote, registry), "save");

        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState(registry);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        AssertProjection(expected, ProductStateProjection.Project(recovered.ActiveQuote, registry), "autosave");
        await recovery.ReleaseAsync();

        AssertProjection(expected, ProductStateProjection.Project(state.DuplicateActiveQuote(), registry), "copy");
        state.SetActive(0);
        AssertProjection(expected, ProductStateProjection.Project(state.AddQuotePorted(source, source), registry), "port");
    }

    private static void SetChoices(Product product, string? variant, IProductCategoryData benefit, int index)
    {
        foreach (var field in product.FieldsFor(variant))
        {
            if (field.Choices is { Count: > 0 })
                benefit.SetFieldValue(field.Key, ProductFieldValue.FromText(field.Choices[index % field.Choices.Count]));
        }
    }

    private static void AssertProjection(
        SortedDictionary<string, string> expected, SortedDictionary<string, string> actual, string operation)
    {
        var paths = expected.Keys.Union(actual.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal);
        var differences = paths.Where(path => !expected.TryGetValue(path, out var before)
            || !actual.TryGetValue(path, out var after) || before != after);
        Assert.True(!differences.Any(), $"{operation} product paths differ:\n{string.Join("\n", differences)}");
    }
}
