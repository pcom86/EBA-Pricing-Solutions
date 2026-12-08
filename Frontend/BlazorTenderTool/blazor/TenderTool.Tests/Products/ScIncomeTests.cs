#nullable enable

using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Products;

public sealed class ScIncomeTests
{
    [Fact]
    public void ProductMetadataUsesReferenceChoicesAndSourceDefaults()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<ScIncomeCategory>(product.New());
        var populated = Assert.IsType<ScIncomeCategory>(product.NewFor());

        Assert.Equal("Spouses & Children's Income Cover", product.Code);
        Assert.Equal("Spouses & Children's Income Cover", product.Name);
        Assert.Equal("Cover in member data", blank.CoverType);
        Assert.False(blank.IncludeConversionOption);
        Assert.Null(blank.Nra);
        Assert.False(blank.DeferredRetirals);
        Assert.Null(blank.DeferredRetirementAge);
        Assert.False(blank.IncludeCoverToContinue);
        Assert.Equal("Cover in member data", populated.CoverType);
        Assert.Equal(65, populated.Nra);
        Assert.Equal(70, populated.DeferredRetirementAge);
        Assert.Equal(
            [
                "cover_type",
                "include_conversion_option",
                "nra",
                "deferred_retirals",
                "deferred_retirement_age",
                "include_cover_to_continue"
            ],
            product.Fields.Select(field => field.Key));
        Assert.Equal(
            ["Cover in member data", "Alternate cover"],
            product.Fields.Single(field => field.Key == "cover_type").Choices);
        Assert.Equal(
            ["55", "60", "65", "Custom"],
            product.Fields.Single(field => field.Key == "nra").Choices);
        Assert.True(product.Fields.Single(field => field.Key == "nra").Editable);
        Assert.Equal("Benefit structure", product.Fields[0].Section);
        Assert.Equal("Cover type", product.Fields[0].Label);
        Assert.True(product.Fields[0].HasDefault);
    }

    [Fact]
    public void NestedTileConversionUsesPythonFallbackAndCoercion()
    {
        var product = CreateProduct();
        var converted = product.FromTile(new ScIncomeTile
        {
            HasCategoryName = true,
            CategoryName = ProductFieldValue.FromBoolean(false),
            Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["cover_type"] = ProductFieldValue.FromInteger(0),
                ["include_conversion_option"] = ProductFieldValue.FromText("yes"),
                ["nra"] = ProductFieldValue.FromNumber(64.5m),
                ["deferred_retirals"] = ProductFieldValue.FromInteger(0),
                ["deferred_retirement_age"] = ProductFieldValue.FromText("69.5"),
                ["include_cover_to_continue"] = ProductFieldValue.FromBoolean(true)
            }
        });

        Assert.Equal("False", converted.CategoryName);
        Assert.Equal("Cover in member data", converted.CoverType);
        Assert.True(converted.IncludeConversionOption);
        Assert.Equal(64.5m, converted.Nra);
        Assert.False(converted.DeferredRetirals);
        Assert.Equal(70, converted.DeferredRetirementAge);
        Assert.True(converted.IncludeCoverToContinue);

        var missing = product.FromTile(new ScIncomeTile());
        Assert.Equal("", missing.CategoryName);
        Assert.Equal("Cover in member data", missing.CoverType);
        Assert.Null(missing.Nra);
        Assert.False(missing.IncludeConversionOption);
    }

    [Fact]
    public void FlatTileDistinguishesMissingAndExplicitNullCategoryNames()
    {
        var product = CreateProduct();
        var missing = Assert.IsType<ScIncomeCategory>(
            product.FromTile(new Dictionary<string, ProductFieldValue?>()));
        var explicitNull = Assert.IsType<ScIncomeCategory>(product.FromTile(
            new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["category_name"] = null
            }));

        Assert.Equal("", missing.CategoryName);
        Assert.Equal("None", explicitNull.CategoryName);
    }

    [Fact]
    public void ValidationChecksChoiceThenNraAndDeferredRules()
    {
        var product = CreateProduct();
        var category = new ScIncomeCategory("Cover in member data")
        {
            CoverType = "Invalid",
            Nra = 54,
            DeferredRetirals = true,
            DeferredRetirementAge = 53
        };

        var issues = product.ValidateFields(category, 2);

        Assert.Collection(
            issues,
            issue =>
            {
                Assert.Equal("cover_type", issue.Field);
                Assert.Equal(
                    "Must be one of: Cover in member data, Alternate cover.",
                    issue.Message);
                Assert.Equal(2, issue.Index);
            },
            issue =>
            {
                Assert.Equal("nra", issue.Field);
                Assert.Equal("NRA must be one of: 55, 60, 65, Custom.", issue.Message);
            },
            issue =>
            {
                Assert.Equal("deferred_retirement_age", issue.Field);
                Assert.Equal("Must be >= NRA.", issue.Message);
            });

        category.CoverType = "Cover in member data";
        category.Nra = 60;
        category.DeferredRetirementAge = null;
        var requiredAge = Assert.Single(product.ValidateFields(category, 2));
        Assert.Equal("deferred_retirement_age", requiredAge.Field);
        Assert.Equal(
            "Required when deferred retirals is Yes.",
            requiredAge.Message);
    }

    private static ScIncome CreateProduct() =>
        new(new CategoryMasterData(new ReferenceData()));

    private sealed class ReferenceData : ICategoryReferenceData
    {
        public IReadOnlyList<CategoryFieldReference> GetFields() =>
        [
            Field("cover_type", "Cover type", "Benefit structure", "text", "Cover in Member Data"),
            Field("include_conversion_option", "Include conversion option", "Additional selections", "bool"),
            Field("nra", "NRA", "NRA", "num", "65", "int"),
            Field("deferred_retirals", "Deferred retirals", "NRA", "bool"),
            Field("deferred_retirement_age", "Deferred retirement age", "NRA", "num", "70", "int"),
            Field("include_cover_to_continue", "Include cover to continue", "Additional selections", "bool")
        ];

        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];

        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() =>
        [
            new("COVER_TYPES_SC", "Cover in member data", 0),
            new("COVER_TYPES_SC", "Alternate cover", 1),
            new("NRA_CHOICES", "55", 0),
            new("NRA_CHOICES", "60", 1),
            new("NRA_CHOICES", "65", 2),
            new("NRA_CHOICES", "Custom", 3),
            new("DEFERRED_NRA_CHOICES", "60", 0),
            new("DEFERRED_NRA_CHOICES", "65", 1),
            new("DEFERRED_NRA_CHOICES", "70", 2),
            new("DEFERRED_NRA_CHOICES", "99", 3)
        ];

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() => [];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];

        private static CategoryFieldReference Field(
            string key,
            string label,
            string section,
            string kind,
            string? defaultValue = null,
            string? numType = null) =>
            new()
            {
                ProductCode = "Spouses & Children's Income Cover",
                ProductLabel = "Spouses & Children's Income Cover",
                FieldKey = key,
                Label = label,
                Section = section,
                Kind = kind,
                NumType = numType,
                Default = defaultValue
            };
    }
}
