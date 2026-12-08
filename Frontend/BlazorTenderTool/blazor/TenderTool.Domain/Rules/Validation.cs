#nullable enable

using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Schemes;
using TenderTool.Domain.Validation;

namespace TenderTool.Domain.Rules;

public static class Validation
{
    public static IReadOnlyList<ValidationIssue> ValidateScheme(Scheme scheme)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        return SchemeValidator.Validate(scheme)
            .Select(issue => issue with { Field = PythonSchemeField(issue.Field) })
            .ToArray();
    }

    public static IReadOnlyList<ValidationIssue> ValidateProducts(
        Product product,
        IReadOnlyList<IProductCategoryData?> categories)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(categories);

        if (categories.Count == 0)
        {
            return
            [
                new ValidationIssue(
                    product.Code,
                    "",
                    -1,
                    $"Add at least one {product.Code} category.",
                    ValidationSeverity.Warning)
            ];
        }

        var issues = new List<ValidationIssue>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < categories.Count; index++)
        {
            var category = categories[index];
            var name = GetCategoryName(category);
            var trimmedName = MemberText.PythonStrip(name);
            if (trimmedName.Length == 0)
            {
                issues.Add(new ValidationIssue(
                    product.Code,
                    "category_name",
                    index,
                    "Category name is required."));
            }
            else if (!string.Equals(name, trimmedName, StringComparison.Ordinal))
            {
                issues.Add(new ValidationIssue(
                    product.Code,
                    "category_name",
                    index,
                    "Remove leading/trailing spaces."));
            }
            else if (seen.Contains(trimmedName.ToLowerInvariant()))
            {
                issues.Add(new ValidationIssue(
                    product.Code,
                    "category_name",
                    index,
                    "Duplicate category name."));
            }

            seen.Add(trimmedName.ToLowerInvariant());

            issues.AddRange(product.ValidateFields(category, index));
        }

        return issues;
    }

    public static IReadOnlyList<ValidationIssue> ValidateCategories(
        CategorySet categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        if (categories.Count == 0)
        {
            return
            [
                new ValidationIssue(
                    "categories",
                    "",
                    -1,
                    "Add at least one category.",
                    ValidationSeverity.Warning)
            ];
        }

        var issues = new List<ValidationIssue>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var category in categories.Items)
        {
            var name = category.Name ?? "";
            var trimmedName = MemberText.PythonStrip(name);
            if (trimmedName.Length == 0)
            {
                issues.Add(new ValidationIssue(
                    "categories",
                    "name",
                    category.Id.Value,
                    "Category name is required."));
            }
            else if (!string.Equals(name, trimmedName, StringComparison.Ordinal))
            {
                issues.Add(new ValidationIssue(
                    "categories",
                    "name",
                    category.Id.Value,
                    "Remove leading/trailing spaces."));
            }
            else if (seen.Contains(trimmedName.ToLowerInvariant()))
            {
                issues.Add(new ValidationIssue(
                    "categories",
                    "name",
                    category.Id.Value,
                    "Duplicate category name."));
            }

            seen.Add(trimmedName.ToLowerInvariant());
        }

        return issues;
    }

    public static IReadOnlyList<ValidationIssue> ValidateQuote(
        Quote quote,
        CategorySet categories,
        CategoryMasterData categoryMasterData,
        OrbMasterData orbMasterData,
        bool includeMembers = true)
    {
        ArgumentNullException.ThrowIfNull(quote);
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(categoryMasterData);
        ArgumentNullException.ThrowIfNull(orbMasterData);

        var issues = new List<ValidationIssue>();
        issues.AddRange(ValidateScheme(quote.Scheme));
        issues.AddRange(ValidateCategories(categories));
        issues.AddRange(ToValidationIssues(
            ProductAvailability.ValidateProductDependencies(quote)));

        foreach (var product in quote.Selection?.Selected() ?? Array.Empty<Product>())
        {
            var allocated = quote.CategoryState
                .AllocatedCategoriesFor(product.Code)
                .OrderBy(categoryId => categoryId.Value)
                .ToArray();
            if (allocated.Length == 0)
            {
                issues.Add(new ValidationIssue(
                    product.Code,
                    "",
                    -1,
                    $"{product.Code} is selected but covers no category.",
                    ValidationSeverity.Warning));
                continue;
            }

            foreach (var categoryId in allocated)
            {
                if (categories.Get(categoryId) is null)
                {
                    issues.Add(new ValidationIssue(
                        product.Code,
                        "",
                        categoryId.Value,
                        "Allocated to a category that no longer exists."));
                    continue;
                }

                var benefit = quote.Benefit(product.Code, categoryId);
                if (benefit is not null)
                {
                    issues.AddRange(product.ValidateFields(benefit, categoryId.Value));
                }

                var detail = quote.Benefits.GetBenefitDetail(product.Code, categoryId);
                if (detail is null)
                {
                    continue;
                }

                issues.AddRange(ToValidationIssues(
                    ProductRules.CheckBenefitDetails(
                        product.Code,
                        detail,
                        categoryId.Value,
                        categoryMasterData)));
                issues.AddRange(ToValidationIssues(
                    ProductRules.CheckOrbFields(
                        product.Code,
                        detail,
                        categoryId.Value,
                        benefit as IProductRuleCategory,
                        orbMasterData)));
                if (detail is not OrbProductDetail || ProductRules.IsOrbActive(benefit as IProductRuleCategory))
                {
                    issues.AddRange(ToValidationIssues(
                        AgeBandIntegration.ValidateRichAgeBands(product.Code, detail, categoryId.Value)));
                }
            }
        }

        issues.AddRange(MemberData.ValidateCustomNra(quote, categories));

        if (quote.PremiumRefund.Enabled)
        {
            issues.AddRange(ToValidationIssues(
                ProductRules.CheckPro(quote.PremiumRefund, categoryMasterData)));
        }

        if (includeMembers)
        {
            issues.AddRange(ValidateMemberCensus(quote, categories, categoryMasterData));
        }

        return issues;
    }

    private static IReadOnlyList<ValidationIssue> ValidateMemberCensus(
        Quote quote, CategorySet categories, CategoryMasterData masterData) =>
        MemberData.ValidateCensus(
            quote.Members.GetSheetRows(MemberData.MasterSheet),
            quote.Scheme.Details.CalculationDate,
            masterData,
            categories.Codes.Select(categoryId => categoryId.Value));

    private static string GetCategoryName(IProductCategoryData? category)
    {
        if (category is IProductRuleCategory ruleCategory
            && ruleCategory.TryGetFieldValue("category_name", out var value)
            && value is { Kind: ProductFieldValueKind.Text })
        {
            return value.Value.TextValue ?? "";
        }

        return "";
    }

    private static string PythonSchemeField(string field) =>
        field switch
        {
            nameof(SchemeDetails.SchemeName) => "scheme_name",
            nameof(SchemeDetails.CommencementDate) => "commencement",
            nameof(SchemeDetails.Broker) => "broker",
            nameof(RatingSelections.RatingRegion) => "country",
            nameof(SchemeDetails.Doer) => "doer",
            nameof(SchemeDetails.Checker) => "checker",
            nameof(RatingSelections.PrimaryIndustry) => "industry",
            nameof(SchemeDetails.QuoteNumber) => "quote_number",
            _ => field
        };

    private static IEnumerable<ValidationIssue> ToValidationIssues(
        IEnumerable<Issue> issues) =>
        issues.Select(issue => new ValidationIssue(
            issue.Area,
            issue.Field,
            issue.Index,
            issue.Message,
            issue.Severity == "warn"
                ? ValidationSeverity.Warning
                : ValidationSeverity.Error));
}
