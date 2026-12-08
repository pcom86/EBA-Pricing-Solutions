#nullable enable

using System.Collections.Frozen;
using TenderTool.Domain.Core;

namespace TenderTool.Domain.Rules;

public static class ProductAvailability
{
    public static IReadOnlySet<string> GlaDependentProducts { get; } =
        new[]
        {
            "Terminal Illness Cover",
            "Accidental Death",
            "Accidental Disability",
            "Dismemberment"
        }.ToFrozenSet(StringComparer.Ordinal);

    public static IReadOnlySet<string> GlaDependentAccelerators { get; } =
        new[] { "LSDB", "CI" }.ToFrozenSet(StringComparer.Ordinal);

    public static bool ProductSelected(
        IProductAvailabilityState quote,
        string? productCode)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return quote.HasAllocatedCategories(productCode);
    }

    public static bool GlaSelected(IProductAvailabilityState quote) =>
        ProductSelected(quote, "GLA");

    public static bool ProductAvailable(
        IProductAvailabilityState quote,
        string? productCode) =>
        !IsGlaDependentProduct(productCode) || GlaSelected(quote);

    public static string ProductUnavailableReason(
        IProductAvailabilityState quote,
        string? productCode) =>
        IsGlaDependentProduct(productCode) && !GlaSelected(quote)
            ? "Requires GLA to be selected first."
            : "";

    public static bool VariantAvailable(
        IProductAvailabilityState quote,
        string? productCode,
        string? variantKey) =>
        !IsGlaDependentAccelerator(productCode)
        || variantKey != "accelerator"
        || GlaSelected(quote);

    public static string VariantUnavailableReason(
        IProductAvailabilityState quote,
        string? productCode,
        string? variantKey) =>
        IsGlaDependentAccelerator(productCode)
            && variantKey == "accelerator"
            && !GlaSelected(quote)
                ? $"{productCode} Accelerator requires GLA."
                : "";

    public static List<Issue> ValidateProductDependencies(
        IProductAvailabilityState quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var issues = new List<Issue>();

        if (GlaSelected(quote))
        {
            return issues;
        }

        foreach (var code in GlaDependentProducts.OrderBy(
            productCode => productCode,
            StringComparer.Ordinal))
        {
            if (ProductSelected(quote, code))
            {
                issues.Add(new Issue(
                    code,
                    "",
                    -1,
                    $"{code} requires GLA."));
            }
        }

        foreach (var code in GlaDependentAccelerators.OrderBy(
            productCode => productCode,
            StringComparer.Ordinal))
        {
            if (ProductSelected(quote, code)
                && quote.VariantOf(code) == "accelerator")
            {
                issues.Add(new Issue(
                    code,
                    "variant",
                    -1,
                    $"{code} Accelerator requires GLA."));
            }
        }

        return issues;
    }

    private static bool IsGlaDependentProduct(string? productCode) =>
        productCode is not null
        && GlaDependentProducts.Contains(productCode);

    private static bool IsGlaDependentAccelerator(string? productCode) =>
        productCode is not null
        && GlaDependentAccelerators.Contains(productCode);
}
