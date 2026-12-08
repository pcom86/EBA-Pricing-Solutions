#nullable enable

using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Rules;

public sealed class ProductAvailabilityTests
{
    [Fact]
    public void ProductSelectedMeansAtLeastOneAllocatedCategory()
    {
        var quote = new AvailabilityState();

        Assert.False(ProductAvailability.ProductSelected(quote, "GLA"));
        Assert.False(ProductAvailability.GlaSelected(quote));
        quote.Select("GLA");
        Assert.True(ProductAvailability.ProductSelected(quote, "GLA"));
        Assert.True(ProductAvailability.GlaSelected(quote));
        Assert.False(ProductAvailability.ProductSelected(quote, null));
        quote.Select(null);
        Assert.True(ProductAvailability.ProductSelected(quote, null));
    }

    [Fact]
    public void GlaDependentProductsRequireGlaAndUseExactReason()
    {
        var quote = new AvailabilityState();

        foreach (var product in ProductAvailability.GlaDependentProducts)
        {
            Assert.False(ProductAvailability.ProductAvailable(quote, product));
            Assert.Equal(
                "Requires GLA to be selected first.",
                ProductAvailability.ProductUnavailableReason(quote, product));
        }

        Assert.True(ProductAvailability.ProductAvailable(quote, "GLA"));
        Assert.True(ProductAvailability.ProductAvailable(quote, "Synthetic"));
        Assert.Equal(
            "",
            ProductAvailability.ProductUnavailableReason(quote, "Synthetic"));

        quote.Select("GLA");
        foreach (var product in ProductAvailability.GlaDependentProducts)
        {
            Assert.True(ProductAvailability.ProductAvailable(quote, product));
            Assert.Equal(
                "",
                ProductAvailability.ProductUnavailableReason(quote, product));
        }
    }

    [Fact]
    public void OnlyExactAcceleratorVariantsForLsdbAndCiRequireGla()
    {
        var quote = new AvailabilityState();

        foreach (var product in ProductAvailability.GlaDependentAccelerators)
        {
            Assert.False(
                ProductAvailability.VariantAvailable(
                    quote,
                    product,
                    "accelerator"));
            Assert.Equal(
                $"{product} Accelerator requires GLA.",
                ProductAvailability.VariantUnavailableReason(
                    quote,
                    product,
                    "accelerator"));
            Assert.True(
                ProductAvailability.VariantAvailable(
                    quote,
                    product,
                    "standalone"));
            Assert.Equal(
                "",
                ProductAvailability.VariantUnavailableReason(
                    quote,
                    product,
                    "standalone"));
            Assert.True(
                ProductAvailability.VariantAvailable(
                    quote,
                    product,
                    "Accelerator"));
        }

        Assert.True(
            ProductAvailability.VariantAvailable(
                quote,
                "Synthetic",
                "accelerator"));
        quote.Select("GLA");
        Assert.True(
            ProductAvailability.VariantAvailable(
                quote,
                "LSDB",
                "accelerator"));
    }

    [Fact]
    public void DependencyIssuesAreOrderedExactAndOnlyForSelectedProducts()
    {
        var quote = new AvailabilityState();
        quote.Select("Terminal Illness Cover");
        quote.Select("Accidental Death");
        quote.Select("Accidental Disability");
        quote.Select("Dismemberment");
        quote.Select("CI");
        quote.Select("LSDB");
        quote.Select("GLA dependent but not selected", "synthetic");
        quote.SetVariant("CI", "accelerator");
        quote.SetVariant("LSDB", "standalone");

        var issues = ProductAvailability.ValidateProductDependencies(quote);

        Assert.Equal(
            [
                ("Accidental Death", "", "Accidental Death requires GLA."),
                ("Accidental Disability", "", "Accidental Disability requires GLA."),
                ("Dismemberment", "", "Dismemberment requires GLA."),
                ("Terminal Illness Cover", "", "Terminal Illness Cover requires GLA."),
                ("CI", "variant", "CI Accelerator requires GLA.")
            ],
            issues.Select(issue =>
                (issue.Area, issue.Field, issue.Message)));
        Assert.All(issues, issue =>
        {
            Assert.Equal(-1, issue.Index);
            Assert.Equal("error", issue.Severity);
        });
    }

    [Fact]
    public void DependencyValidationDoesNotMutateStateAndClearsWhenGlaIsSelected()
    {
        var quote = new AvailabilityState();
        quote.Select("CI");
        quote.SetVariant("CI", "accelerator");
        var selectedBefore = quote.SelectedProducts.ToArray();
        var variantsBefore = quote.Variants.ToArray();

        Assert.Single(ProductAvailability.ValidateProductDependencies(quote));
        Assert.Equal(selectedBefore, quote.SelectedProducts);
        Assert.Equal(variantsBefore, quote.Variants);

        quote.Select("GLA");
        Assert.Empty(ProductAvailability.ValidateProductDependencies(quote));
    }

    private sealed class AvailabilityState : IProductAvailabilityState
    {
        public HashSet<string?> SelectedProducts { get; } =
            new(StringComparer.Ordinal);
        public Dictionary<string, string?> Variants { get; } =
            new(StringComparer.Ordinal);

        public bool HasAllocatedCategories(string? productCode) =>
            SelectedProducts.Contains(productCode);

        public string? VariantOf(string productCode) =>
            Variants.TryGetValue(productCode, out var variant)
                ? variant
                : null;

        public void Select(string? productCode, string? variant = null)
        {
            SelectedProducts.Add(productCode);
            if (productCode is not null)
            {
                Variants[productCode] = variant;
            }
        }

        public void SetVariant(string productCode, string? variant) =>
            Variants[productCode] = variant;
    }
}
