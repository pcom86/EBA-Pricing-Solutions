#nullable enable

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;

namespace TenderTool.Tests.Persistence;

public sealed class ProductPropertyPersistenceTests
{
    [Fact]
    public async Task EachWritableProductPropertySurvivesDocumentRoundTrip()
    {
        using var provider = new ServiceCollection()
            .AddLocalProducts(await LocalProductReferenceTests.LoadRealAsync()).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var persistence = new StatePersistence(registry);

        foreach (var product in registry.Products)
        {
            var sample = product.New();
            foreach (var property in sample.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(property => property.CanRead && property.SetMethod?.IsPublic == true))
            {
                var state = new AppState(registry);
                var id = state.AddCategory("Synthetic")!.Id;
                state.ActiveQuote.SetAllocated(product.Code, id, true);
                var original = state.ActiveQuote.Benefit(product.Code, id)!;
                property.SetValue(original, SampleValue(property));
                var expected = property.GetValue(original);

                var restored = persistence.LoadStateFromDocument(persistence.SaveStateToDocument(state));
                var actual = property.GetValue(restored.ActiveQuote.Benefit(product.Code, id)!);

                Assert.True(Equals(expected, actual),
                    $"{product.Code}.{property.Name}: expected '{expected}', got '{actual}'.");

                var duplicate = state.DuplicateActiveQuote();
                var duplicateValue = property.GetValue(duplicate.Benefit(product.Code, id)!);
                Assert.True(Equals(expected, duplicateValue),
                    $"Copy omitted {product.Code}.{property.Name}: expected '{expected}', got '{duplicateValue}'.");

                state.SetActive(0);
                var port = state.AddQuotePorted(state.ActiveQuote, null);
                var portValue = property.GetValue(port.Benefit(product.Code, id)!);
                Assert.True(Equals(expected, portValue),
                    $"Port omitted {product.Code}.{property.Name}: expected '{expected}', got '{portValue}'.");
            }
        }
    }

    private static object? SampleValue(PropertyInfo property)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (type == typeof(string)) return "Synthetic";
        if (type == typeof(bool)) return true;
        if (type == typeof(int)) return 61;
        if (type == typeof(decimal)) return 3.125m;
        if (type == typeof(ProductFieldValue)) return ProductFieldValue.FromInteger(24);
        throw new InvalidOperationException(
            $"Decide how to test persistence of {property.DeclaringType!.Name}.{property.Name} ({type.Name}).");
    }
}
