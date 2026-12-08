#nullable enable

using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Products;

public sealed class SpouseLsdbTests
{
    [Fact]
    public void ProductMetadataUsesReferenceDataAndNewForDefaults()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<SpouseLsdbCategory>(product.New());
        var populated = Assert.IsType<SpouseLsdbCategory>(product.NewFor());

        Assert.Equal("Spouse - LSDB", product.Code);
        Assert.Equal("Spouse — LSDB", product.Name);
        Assert.Equal("Multiple", blank.CoverType);
        Assert.Equal("Age Bands", populated.CoverType);
        Assert.Null(blank.BenefitMultiple);
        Assert.Null(blank.MaximumCover);
        Assert.Null(blank.Nra);
        Assert.Null(blank.DeferredRetirementAge);
        Assert.Equal(2m, populated.BenefitMultiple);
        Assert.Equal(1000000m, populated.MaximumCover);
        Assert.Equal(65, populated.Nra);
        Assert.Equal(70, populated.DeferredRetirementAge);
        Assert.Equal(
            [
                "cover_type",
                "benefit_multiple",
                "maximum_cover",
                "nra",
                "deferred_retirals",
                "deferred_retirement_age",
                "include_cover_to_continue"
            ],
            product.Fields.Select(field => field.Key));
        Assert.Equal(
            ["Multiple", "Age Bands", "Cover in member data"],
            product.Fields.Single(field => field.Key == "cover_type").Choices);
        Assert.True(product.Fields.Single(field => field.Key == "nra").Editable);
        Assert.DoesNotContain(product.Fields,
            field => field.Key is "include_conversion_option" or "ctc_definition");
        Assert.Equal("Benefit structure", product.Fields[0].Section);
    }

    [Fact]
    public void FieldEnabledPredicatesFollowCoverTypeRetirementAndConversionFlags()
    {
        var product = CreateProduct();
        var multiple = product.Fields.Single(field => field.Key == "benefit_multiple");
        var age = product.Fields.Single(field => field.Key == "deferred_retirement_age");

        Assert.True(multiple.IsEnabled(new SpouseLsdbCategory("Multiple")));
        Assert.False(multiple.IsEnabled(new SpouseLsdbCategory("Age Bands")));
        Assert.False(age.IsEnabled(new SpouseLsdbCategory("Multiple")));
        Assert.True(age.IsEnabled(new SpouseLsdbCategory("Multiple")
        {
            DeferredRetirals = true
        }));
        Assert.DoesNotContain(product.Fields,
            field => field.Key is "include_conversion_option" or "ctc_definition");
    }

    [Fact]
    public void TileConversionUsesPythonStringificationFalseyFallbackAndCoercion()
    {
        var product = CreateProduct();
        var converted = product.FromTile(new SpouseLsdbTile
        {
            HasCategoryName = true,
            CategoryName = ProductFieldValue.FromBoolean(false),
            Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["cover_type"] = ProductFieldValue.FromInteger(0),
                ["benefit_multiple"] = ProductFieldValue.FromText("1.5"),
                ["maximum_cover"] = ProductFieldValue.FromText("R 1,000,000"),
                ["nra"] = ProductFieldValue.FromNumber(64.5m),
                ["deferred_retirals"] = ProductFieldValue.FromText("yes"),
                ["deferred_retirement_age"] = ProductFieldValue.FromText("69.5"),
                ["include_cover_to_continue"] = ProductFieldValue.FromText("no"),
                ["ctc_definition"] = ProductFieldValue.FromText("Own occupation")
            }
        });

        Assert.Equal("False", converted.CategoryName);
        Assert.Equal("Multiple", converted.CoverType);
        Assert.Equal(1.5m, converted.BenefitMultiple);
        Assert.Equal(1000000m, converted.MaximumCover);
        Assert.Equal(64.5m, converted.Nra);
        Assert.True(converted.DeferredRetirals);
        Assert.Equal(70, converted.DeferredRetirementAge);
        Assert.False(converted.HasField("include_conversion_option"));
        Assert.False(converted.IncludeCoverToContinue);
        Assert.False(converted.HasField("ctc_definition"));

        var missing = product.FromTile(new SpouseLsdbTile());
        Assert.Equal("", missing.CategoryName);
        Assert.Equal("Multiple", missing.CoverType);
        Assert.Null(missing.Nra);
        Assert.False(missing.HasField("ctc_definition"));

        var explicitNull = Assert.IsType<SpouseLsdbCategory>(product.FromTile(
            new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["category_name"] = null
            }));
        Assert.Equal("None", explicitNull.CategoryName);
    }

    [Fact]
    public void ValidationUsesChoiceBenefitCapAndRetirementRulesInOrder()
    {
        var product = CreateProduct();
        var category = new SpouseLsdbCategory("Multiple")
        {
            CoverType = "Invalid",
            BenefitMultiple = 3m,
            MaximumCover = 1000001m,
            Nra = 54,
            DeferredRetirals = true,
            DeferredRetirementAge = 53,
            IncludeCoverToContinue = true
        };

        var issues = product.ValidateFields(category, 2);

        Assert.Collection(
            issues,
            issue =>
            {
                Assert.Equal("cover_type", issue.Field);
                Assert.Equal(
                    "Must be one of: Multiple, Age Bands, Cover in member data.",
                    issue.Message);
            },
            issue =>
            {
                Assert.Equal("maximum_cover", issue.Field);
                Assert.Equal("Maximum cover must not exceed 1,000,000.", issue.Message);
                Assert.Equal(ValidationSeverity.Error, issue.Severity);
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

        var multipleIssue = Assert.Single(product.ValidateFields(
            new SpouseLsdbCategory("Multiple")
            {
                BenefitMultiple = 3m,
                Nra = 65
            },
            0));
        Assert.Equal("benefit_multiple", multipleIssue.Field);
        Assert.Equal("Must be between 0 and 2.", multipleIssue.Message);
    }

    private static SpouseLsdb CreateProduct() =>
        new(new CategoryMasterData(new ReferenceData()));

    private sealed class ReferenceData : ICategoryReferenceData
    {
        public IReadOnlyList<CategoryFieldReference> GetFields() =>
        [
            Field("cover_type", "Cover type", "Benefit structure", "text", "Age Bands"),
            Field("benefit_multiple", "Benefit multiple", "Benefit structure", "num", "2", "float"),
            Field("maximum_cover", "Maximum cover", "Cover amounts", "num", "1000000", "float"),
            Field("nra", "NRA", "NRA", "num", "65", "int"),
            Field("deferred_retirals", "Deferred retirals", "NRA", "bool"),
            Field("deferred_retirement_age", "Deferred retirement age", "NRA", "num", "70", "int"),
            Field("include_cover_to_continue", "Include cover to continue", "Additional selections", "bool"),
            Field("include_conversion_option", "Include conversion option", "Additional selections", "bool"),
            Field("ctc_definition", "CTC definition", "Additional selections", "text", "Other disability")
        ];

        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];

        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() =>
        [
            new("COVER_TYPES_STD", "Multiple", 0),
            new("COVER_TYPES_STD", "Age Bands", 1),
            new("COVER_TYPES_STD", "Cover in member data", 2),
            new("NRA_CHOICES", "55", 0),
            new("NRA_CHOICES", "60", 1),
            new("NRA_CHOICES", "65", 2),
            new("NRA_CHOICES", "Custom", 3),
            new("DEFERRED_NRA_CHOICES", "60", 0),
            new("DEFERRED_NRA_CHOICES", "65", 1),
            new("DEFERRED_NRA_CHOICES", "70", 2),
            new("DEFERRED_NRA_CHOICES", "99", 3),
            new("CTC_DEFS", "Other disability", 0),
            new("CTC_DEFS", "Own occupation", 1)
        ];

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() =>
        [
            new("BENEFIT_MULTIPLE_MAX", "Spouse - LSDB", "2", null),
            new("MAX_COVER_CAP", "Spouse - LSDB", "1000000", "false")
        ];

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
                ProductCode = "Spouse - LSDB",
                ProductLabel = "Spouse — LSDB",
                FieldKey = key,
                Label = label,
                Section = section,
                Kind = kind,
                NumType = numType,
                Default = defaultValue
            };
    }
}
