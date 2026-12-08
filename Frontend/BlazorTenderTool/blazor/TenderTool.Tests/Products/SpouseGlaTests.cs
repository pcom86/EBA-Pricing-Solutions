#nullable enable

using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Products;

public sealed class SpouseGlaTests
{
    [Fact]
    public void ProductMetadataUsesReferenceDataAndNewForDefaults()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<SpouseGlaCategory>(product.New());
        var populated = Assert.IsType<SpouseGlaCategory>(product.NewFor());

        Assert.Equal("Spouse - GLA", product.Code);
        Assert.Equal("Spouse — GLA", product.Name);
        Assert.False(blank.UseSpMemberData);
        Assert.Equal("Multiple", blank.CoverType);
        Assert.Null(blank.BenefitMultiple);
        Assert.Null(blank.MaximumCover);
        Assert.Null(blank.Nra);
        Assert.Null(blank.DeferredRetirementAge);
        Assert.Equal("", blank.CtcDefinition);
        Assert.Equal(2m, populated.BenefitMultiple);
        Assert.Equal(2000000m, populated.MaximumCover);
        Assert.Equal(65, populated.Nra);
        Assert.Equal(70, populated.DeferredRetirementAge);
        Assert.Equal("Other disability", populated.CtcDefinition);
        Assert.Equal(
            [
                "use_sp_member_data",
                "cover_type",
                "benefit_multiple",
                "maximum_cover",
                "nra",
                "deferred_retirals",
                "deferred_retirement_age",
                "include_conversion_option",
                "include_cover_to_continue",
                "ctc_definition"
            ],
            product.Fields.Select(field => field.Key));
        Assert.Equal(
            ["Multiple", "Age Bands", "Cover in member data"],
            product.Fields.Single(field => field.Key == "cover_type").Choices);
        Assert.Equal(
            ["Other disability", "Own occupation"],
            product.Fields.Single(field => field.Key == "ctc_definition").Choices);
        Assert.True(product.Fields.Single(field => field.Key == "nra").Editable);
        Assert.Equal("Structure", product.Fields[0].Section);
    }

    [Fact]
    public void FieldEnabledPredicatesFollowCoverTypeRetirementAndConversionFlags()
    {
        var product = CreateProduct();
        var multiple = product.Fields.Single(field => field.Key == "benefit_multiple");
        var age = product.Fields.Single(field => field.Key == "deferred_retirement_age");
        var ctc = product.Fields.Single(field => field.Key == "ctc_definition");

        Assert.True(multiple.IsEnabled(new SpouseGlaCategory("Multiple")));
        Assert.False(multiple.IsEnabled(new SpouseGlaCategory("Age Bands")));
        Assert.False(age.IsEnabled(new SpouseGlaCategory("Multiple")));
        Assert.True(age.IsEnabled(new SpouseGlaCategory("Multiple")
        {
            DeferredRetirals = true
        }));
        Assert.False(ctc.IsEnabled(new SpouseGlaCategory("Multiple")));
        Assert.True(ctc.IsEnabled(new SpouseGlaCategory("Multiple")
        {
            IncludeConversionOption = true
        }));
    }

    [Fact]
    public void TileConversionUsesPythonStringificationFalseyFallbackAndCoercion()
    {
        var product = CreateProduct();
        var converted = product.FromTile(new SpouseGlaTile
        {
            HasCategoryName = true,
            CategoryName = ProductFieldValue.FromBoolean(false),
            Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["use_sp_member_data"] = ProductFieldValue.FromText("yes"),
                ["cover_type"] = ProductFieldValue.FromInteger(0),
                ["benefit_multiple"] = ProductFieldValue.FromText("1.5"),
                ["maximum_cover"] = ProductFieldValue.FromText("R 2,000,000"),
                ["nra"] = ProductFieldValue.FromNumber(64.5m),
                ["deferred_retirals"] = ProductFieldValue.FromBoolean(true),
                ["deferred_retirement_age"] = ProductFieldValue.FromText("69.5"),
                ["include_conversion_option"] = ProductFieldValue.FromInteger(1),
                ["include_cover_to_continue"] = ProductFieldValue.FromText("no"),
                ["ctc_definition"] = ProductFieldValue.FromInteger(0)
            }
        });

        Assert.Equal("False", converted.CategoryName);
        Assert.True(converted.UseSpMemberData);
        Assert.Equal("Multiple", converted.CoverType);
        Assert.Equal(1.5m, converted.BenefitMultiple);
        Assert.Equal(2000000m, converted.MaximumCover);
        Assert.Equal(64.5m, converted.Nra);
        Assert.True(converted.DeferredRetirals);
        Assert.Equal(70, converted.DeferredRetirementAge);
        Assert.True(converted.IncludeConversionOption);
        Assert.False(converted.IncludeCoverToContinue);
        Assert.Equal("", converted.CtcDefinition);

        var missing = product.FromTile(new SpouseGlaTile());
        Assert.Equal("", missing.CategoryName);
        Assert.Equal("Multiple", missing.CoverType);
        Assert.Null(missing.Nra);
        Assert.Equal("", missing.CtcDefinition);
    }

    [Fact]
    public void FlatTilePreservesExplicitNullCategoryName()
    {
        var product = CreateProduct();
        var category = Assert.IsType<SpouseGlaCategory>(product.FromTile(
            new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["category_name"] = null
            }));

        Assert.Equal("None", category.CategoryName);
    }

    [Fact]
    public void ValidationUsesChoiceBenefitCapAndRetirementRulesInOrder()
    {
        var product = CreateProduct(softCoverCap: true);
        var category = new SpouseGlaCategory("Multiple")
        {
            CoverType = "Invalid",
            BenefitMultiple = 3m,
            MaximumCover = 2000001m,
            Nra = 54,
            DeferredRetirals = true,
            DeferredRetirementAge = 53,
            IncludeConversionOption = true,
            CtcDefinition = "Invalid"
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
                Assert.Equal("ctc_definition", issue.Field);
                Assert.Equal(
                    "Must be one of: Other disability, Own occupation.",
                    issue.Message);
            },
            issue =>
            {
                Assert.Equal("maximum_cover", issue.Field);
                Assert.Equal(
                    "Above the usual maximum of 2,000,000 — non-standard, confirm before pricing.",
                    issue.Message);
                Assert.Equal(ValidationSeverity.Warning, issue.Severity);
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
            new SpouseGlaCategory("Multiple")
            {
                BenefitMultiple = 3m,
                Nra = 65
            },
            0));
        Assert.Equal("benefit_multiple", multipleIssue.Field);
        Assert.Equal("Must be between 0 and 2.", multipleIssue.Message);

        var hardCapProduct = CreateProduct(softCoverCap: false);
        var hardCapCategory = new SpouseGlaCategory("Multiple")
        {
            BenefitMultiple = 2m,
            MaximumCover = 2000001m,
            Nra = 65
        };
        var hardCap = Assert.Single(hardCapProduct.ValidateFields(hardCapCategory, 0));
        Assert.Equal("Maximum cover must not exceed 2,000,000.", hardCap.Message);
        Assert.Equal(ValidationSeverity.Error, hardCap.Severity);
    }

    private static SpouseGla CreateProduct(bool softCoverCap = true) =>
        new(new CategoryMasterData(new ReferenceData(softCoverCap)));

    private sealed class ReferenceData(bool softCoverCap) : ICategoryReferenceData
    {
        public IReadOnlyList<CategoryFieldReference> GetFields() =>
        [
            Field("use_sp_member_data", "Use SP member data?", "Structure", "bool"),
            Field("cover_type", "Cover type", "Benefit structure", "text", "Multiple"),
            Field("benefit_multiple", "Benefit multiple", "Benefit structure", "num", "2", "float"),
            Field("maximum_cover", "Maximum cover", "Cover amounts", "num", "2000000", "float"),
            Field("nra", "NRA", "NRA", "num", "65", "int"),
            Field("deferred_retirals", "Deferred retirals", "NRA", "bool"),
            Field("deferred_retirement_age", "Deferred retirement age", "NRA", "num", "70", "int"),
            Field("include_conversion_option", "Include conversion option", "Additional selections", "bool"),
            Field("include_cover_to_continue", "Include cover to continue", "Additional selections", "bool"),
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
            new("BENEFIT_MULTIPLE_MAX", "Spouse - GLA", "2", null),
            new(
                "MAX_COVER_CAP",
                "Spouse - GLA",
                "2000000",
                softCoverCap ? "true" : "false")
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
                ProductCode = "Spouse - GLA",
                ProductLabel = "Spouse — GLA",
                FieldKey = key,
                Label = label,
                Section = section,
                Kind = kind,
                NumType = numType,
                Default = defaultValue
            };
    }
}
