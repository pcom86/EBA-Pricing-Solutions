#nullable enable

using TenderTool.Domain.Claims;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Application.Claims;

public sealed class ClaimsExperienceReview(
    ProductRegistry products, ClaimsRuleSettings settings, TimeProvider timeProvider)
{
    public ClaimsValidationResult Review(Quote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var findings = new List<ClaimsFinding>();
        var selected = quote.CategoryState.AllocatedProductCodes
            .Where(quote.IsProductInScope).ToArray();
        if (selected.Length == 0)
            findings.Add(new("products-missing", ClaimsFindingSeverity.Error, string.Empty,
                "Select at least one product before reviewing claims requirements."));
        var histories = new List<ClaimsProductHistory>();
        foreach (var history in quote.ClaimsHistories)
        {
            var resolved = products.Resolve(history.ProductCode).Product;
            if (resolved is null)
            {
                findings.Add(new("unknown-product", ClaimsFindingSeverity.Error, history.ProductCode,
                    $"Claims experience has an unknown product: {history.ProductCode}."));
                continue;
            }

            var copy = history.Copy();
            copy.ProductCode = resolved.Code;
            histories.Add(copy);
            if (!selected.Contains(resolved.Code, StringComparer.Ordinal))
                findings.Add(new("product-not-selected", ClaimsFindingSeverity.Warning, resolved.Code,
                    $"Claims experience for {resolved.Code} is retained but that product is not selected."));
        }

        var validator = new ClaimsExperienceValidator(settings, new InsurerNameComparer());
        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        findings.AddRange(validator.Validate(selected, histories, today).Findings);
        return new ClaimsValidationResult(findings);
    }

    public IReadOnlyList<Product> SelectedProducts(Quote quote) =>
        products.Products.Where(product => quote.IsProductInScope(product.Code)).ToArray();
}
