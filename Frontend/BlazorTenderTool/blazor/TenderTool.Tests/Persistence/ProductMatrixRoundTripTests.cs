#nullable enable

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Persistence;
using TenderTool.Application.Quotes;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;
using Xunit.Abstractions;

namespace TenderTool.Tests.Persistence;

public sealed class ProductMatrixRoundTripTests(ITestOutputHelper output)
{
    [Fact]
    public async Task EveryRegistryFieldAndShapeSurvivesPersistenceAndTransfer()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection().AddLocalProducts(references).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        Assert.Equal(15, registry.Products.Count);
        Assert.Equal(6, registry.Products.Sum(product => product.Variants.Count));
        var expectedCount = registry.Products.Sum(product => product.Variants.Count == 0
            ? product.GridRows().Count * 3
            : product.Variants.Sum(variant => product.GridRows(variant.Key).Count * 3));
        await using var database = await AutosaveTestDatabase.CreateAsync();
        var persistence = new StatePersistence(registry);
        var repository = new SqliteAutosaveRepository(database, persistence, database.Options, database.Clock);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var product in registry.Products)
        {
            var variants = product.Variants.Count == 0
                ? new string?[] { null }
                : product.Variants.Select(variant => (string?)variant.Key).ToArray();
            foreach (var registeredField in product.Fields)
                Assert.True(variants.Any(registeredField.AppliesToVariant),
                    $"{product.Code} | (no registered variant) | {registeredField.Key} | (all shapes): " +
                    "field has no classified applicable variant.");
            foreach (var variant in variants)
            foreach (var field in product.GridRows(variant))
            for (var shape = 0; shape <= 2; shape++)
            {
                var key = $"{product.Code} | {variant ?? "(plain)"} | {field.Key} | {ProductMatrixFixture.Shape(shape)}";
                Assert.True(keys.Add(key), $"Duplicate matrix key: {key}");
                Assert.True(new[] { "name", "bool", "num", "text" }.Contains(field.Kind),
                    $"{key}: unclassified field kind '{field.Kind}'.");
                Assert.True(field.Kind != "num" || field.NumType is "int" or "float",
                    $"{key}: unclassified numeric type '{field.NumType}'.");
                Assert.True(field.Kind != "text" || field.Choices is not null,
                    $"{key}: a text field without choices has no classified product editor.");
                var (state, value) = ProductMatrixFixture.Create(registry, product, variant, field, shape);
                await VerifyPersistence(state, registry, persistence, repository, key);
                VerifyTransfers(state, registry, key);
                output.WriteLine("PRODUCT_MATRIX " + JsonSerializer.Serialize(new
                {
                    Product = product.Code, ProductName = product.Name, DefaultVariant = product.DefaultVariant(),
                    Variant = variant ?? "(plain)", CategoryType = product.NewFor(variant).GetType().FullName,
                    Field = field.Key, FieldKind = field.Kind, NumericType = field.NumType,
                    Control = field.Kind switch
                    {
                        "name" => "name",
                        "bool" => "checkbox",
                        "num" when field.Choices is not null && !field.Editable => "numeric choice",
                        "num" => "numeric input",
                        "text" => "choice",
                        _ => throw new InvalidOperationException($"Unclassified field kind '{field.Kind}'.")
                    },
                    FreeTextAllowed = field.Editable,
                    Choices = field.Choices, ApplicableVariants = field.Variants,
                    field.HasDefault, field.DefaultValue,
                    ReferenceMetadata = references.Fields.Where(item =>
                        item.ProductCode == product.Code && item.FieldKey == field.Key)
                        .Select(item => new { item.Variant, item.OptionGroup, item.Min, item.Max, item.EnabledWhen }),
                    AllocationShape = ProductMatrixFixture.Shape(shape), Value = value,
                    Conditional = field.EnabledWhen is not null || field.VisibleWhen is not null,
                    HasEnablementCondition = field.EnabledWhen is not null,
                    HasVisibilityCondition = field.VisibleWhen is not null,
                    SaveLoad = "PASS", Autosave = "PASS", Copy = "PASS", Port = "PASS"
                }));
            }
        }
        Assert.NotEmpty(keys);
        Assert.Equal(expectedCount, keys.Count);
        output.WriteLine($"PRODUCT_MATRIX_EXPECTED {expectedCount}");
        output.WriteLine($"PRODUCT_MATRIX_COUNT {keys.Count}");
    }

    internal static async Task VerifyPersistence(AppState state, ProductRegistry registry,
        StatePersistence persistence, SqliteAutosaveRepository repository, string key)
    {
        var expected = ProductStateProjection.Project(state.ActiveQuote, registry);
        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));
        SemanticProjectionWriter.AssertEqual(expected, ProductStateProjection.Project(restored.ActiveQuote, registry), key + " save");
        var session = new LocalAutosaveSession(state, repository);
        await session.SaveAsync();
        var saved = session.Current!;
        await session.ReleaseAsync();
        var recovered = new AppState(registry);
        var recovery = new LocalAutosaveSession(recovered, repository);
        await recovery.RecoverAsync(saved);
        SemanticProjectionWriter.AssertEqual(expected, ProductStateProjection.Project(recovered.ActiveQuote, registry), key + " autosave");
        await recovery.ReleaseAsync();
    }

    internal static void VerifyTransfers(AppState state, ProductRegistry registry, string key)
    {
        state.SetActive(0);
        var expected = ProductStateProjection.Project(state.Quotes[0], registry);
        var empty = ProductStateProjection.Project(state.Quotes[1], registry);
        var service = new QuoteService(state);
        Assert.True(service.TryDuplicateActiveQuote().Succeeded, key + " copy failed");
        SemanticProjectionWriter.AssertEqual(expected, ProductStateProjection.Project(state.ActiveQuote, registry), key + " copy");
        state.RemoveQuote(2);
        foreach (int? benefit in new int?[] { null, 0, 1 })
        foreach (int? member in new int?[] { null, 0, 1 })
        {
            state.SetActive(0);
            Assert.True(service.TryAddPortedQuote(benefit, member).Succeeded, key + " port failed");
            SemanticProjectionWriter.AssertEqual(benefit == 0 ? expected : empty,
                ProductStateProjection.Project(state.ActiveQuote, registry), $"{key} port {benefit}/{member}");
            state.RemoveQuote(2);
        }
    }
}
