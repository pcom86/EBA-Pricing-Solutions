#nullable enable

using System.Reflection;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Schemes;

namespace TenderTool.Tests.Persistence;

public sealed class PersistenceRootInventoryTests
{
    [Fact]
    public void RootPropertiesRequireAnExplicitPersistenceDisposition()
    {
        Check<AppState>("ActiveIndex", "ActiveQuote", "CanAddQuote", "Categories", "Quotes", "Scheme", "Summary");
        Check<Scheme>("Commission", "Details", "Fees", "Rating");
        Check<Quote>("Benefits", "CategoryState", "ClaimsHistories", "Members", "Name", "PreferredVariants", "PremiumRefund",
            "ProductBenefits", "Scheme", "SchemeCodes", "Selection");
        Check<QuoteCategoryState>("AllocatedProductCodes");
        Check<BenefitPortfolio>("ProductCodes");
        Check<MemberCensus>("Lineage", "MemberReferences", "MemberSheetNames");
        Check<CategorySet>("Codes", "Count", "Items");
        Check<Category>("Id", "Name");
        Check<Selection>("State");
        Check<QuoteLineage>("Changes", "CreatedAt", "DerivedFromDatasetId", "FinalSnapshot",
            "InitialSnapshot", "LineageStatus", "QuoteDatasetId", "SchemaVersion", "SourceDatasetId");
    }

    private static void Check<T>(params string[] classified)
    {
        var properties = typeof(T).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => property.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(classified.Order(StringComparer.Ordinal), properties);
    }
}
