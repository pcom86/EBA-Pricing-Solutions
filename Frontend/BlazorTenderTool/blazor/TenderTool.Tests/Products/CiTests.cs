#nullable enable

using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Products;

public sealed class CiTests
{
    [Fact]
    public void MetadataUsesReferenceChoicesDefaultsAndVariantFields()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<CiCategory>(product.New());
        var standalone = Assert.IsType<CiCategory>(
            product.NewFor(CiVariants.Standalone));
        var accelerator = Assert.IsType<CiCategory>(
            product.NewFor(CiVariants.Accelerator));

        Assert.Equal("CI", product.Code);
        Assert.Equal("Critical Illness", product.Name);
        Assert.Equal(CiVariants.Standalone, blank.Variant);
        Assert.Equal("Core", blank.ProductOption);
        Assert.Equal("Multiple", blank.CoverType);
        Assert.Equal("No", blank.IncludeOrb);
        Assert.Null(blank.BenefitMultiple);
        Assert.Null(blank.MaximumCoverAmount);
        Assert.Equal(2m, standalone.BenefitMultiple);
        Assert.Equal(1750000m, standalone.MaximumCoverAmount);
        Assert.Equal(1750000m, accelerator.MaximumCoverAmount);
        Assert.Equal(65, standalone.Nra);
        Assert.Equal(70, standalone.DeferredRetirementAge);
        Assert.Equal("30 days", standalone.ReinstatementPeriod);
        Assert.Equal("30 days", accelerator.ReinstatementPeriod);

        Assert.Equal(
            [
                "product_option",
                "cover_type",
                "benefit_multiple",
                "maximum_cover_amount",
                "maximum_cover_amount",
                "include_orb",
                "nra",
                "deferred_retirals",
                "deferred_retirement_age",
                "include_conversion_option",
                "reinstatement_of_gla_cover",
                "reinstatement_period",
                "reinstatement_period",
                "cover_to_continue"
            ],
            product.Fields.Select(field => field.Key));
        Assert.Equal(
            ["Core", "Restricted Option"],
            product.Fields.Single(field => field.Key == "product_option").Choices);
        Assert.Equal(
            ["30 days", "90 days"],
            product.Fields.Single(field =>
                field.Key == "reinstatement_period"
                && field.Variants!.Contains(CiVariants.Standalone)).Choices);
        Assert.Equal(
            ["30 days", "90 days", "12 months"],
            product.Fields.Single(field =>
                field.Key == "reinstatement_period"
                && field.Variants!.Contains(CiVariants.Accelerator)).Choices);
    }

    [Fact]
    public void ConversionEligibilityUsesReferenceMetadata()
    {
        var product = CreateProduct();
        var conversion = product.Fields.Single(
            field => field.Key == "include_conversion_option");

        Assert.True(conversion.IsEnabled(new CiCategory(
            "Core",
            "Multiple",
            "No")));
        Assert.False(conversion.IsEnabled(new CiCategory(
            "Restricted Option",
            "Multiple",
            "No")));
        Assert.True(conversion.IsEnabled(new CiCategory(
            "Unlisted Option",
            "Multiple",
            "No")));
    }

    [Fact]
    public void CoverToContinueIsAcceleratorOnly()
    {
        var product = CreateProduct();

        Assert.DoesNotContain(
            product.FieldsFor(CiVariants.Standalone),
            field => field.Key == "cover_to_continue");
        Assert.Contains(
            product.FieldsFor(CiVariants.Accelerator),
            field => field.Key == "cover_to_continue");
    }

    [Fact]
    public void TileConversionUsesDefaultsCoercionAndVariantSelection()
    {
        var product = CreateProduct();
        var converted = product.FromTile(new CiTile
        {
            HasCategoryName = true,
            CategoryName = ProductFieldValue.FromBoolean(false),
            Selection = new ProductVariantTile
            {
                CiType = ProductFieldValue.FromText("Accelerator"),
                Fields = new Dictionary<string, ProductFieldValue?>(
                    StringComparer.Ordinal)
                {
                    ["product_option"] =
                        ProductFieldValue.FromText("Restricted Option"),
                    ["cover_type"] = ProductFieldValue.FromInteger(0),
                    ["benefit_multiple"] = ProductFieldValue.FromText("3.5"),
                    ["maximum_cover_amount"] =
                        ProductFieldValue.FromText("1,000,000"),
                    ["include_orb"] = ProductFieldValue.FromText(null),
                    ["nra"] = ProductFieldValue.FromNumber(64.5m),
                    ["deferred_retirals"] = ProductFieldValue.FromText("yes"),
                    ["deferred_retirement_age"] =
                        ProductFieldValue.FromText("70.5"),
                    ["include_conversion_option"] =
                        ProductFieldValue.FromText("Y"),
                    ["reinstatement_of_gla_cover"] =
                        ProductFieldValue.FromInteger(1),
                    ["reinstatement_period"] =
                        ProductFieldValue.FromText("90 days"),
                    ["cover_to_continue"] = ProductFieldValue.FromBoolean(true)
                }
            }
        });

        Assert.Equal("False", converted.CategoryName);
        Assert.Equal(CiVariants.Accelerator, converted.Variant);
        Assert.Equal("Restricted Option", converted.ProductOption);
        Assert.Equal("Multiple", converted.CoverType);
        Assert.Equal(3.5m, converted.BenefitMultiple);
        Assert.Equal(1000000m, converted.MaximumCoverAmount);
        Assert.Equal("No", converted.IncludeOrb);
        Assert.Equal(64.5m, converted.Nra);
        Assert.True(converted.DeferredRetirals);
        Assert.Equal(70, converted.DeferredRetirementAge);
        Assert.True(converted.IncludeConversionOption);
        Assert.True(converted.ReinstatementOfGlaCover);
        Assert.Equal("90 days", converted.ReinstatementPeriod);
        Assert.True(converted.CoverToContinue);

        var missing = product.FromTile(new CiTile());
        Assert.Equal(CiVariants.Standalone, missing.Variant);
        Assert.Equal("Core", missing.ProductOption);
        Assert.Equal("Multiple", missing.CoverType);
        Assert.Equal("No", missing.IncludeOrb);
        Assert.Null(missing.Nra);
    }

    [Fact]
    public void UnknownProductOptionUsesOrdinaryChoiceValidation()
    {
        var product = CreateProduct();
        var category = new CiCategory(
            "Core",
            "Multiple",
            "No")
        {
            ProductOption = "Unlisted Option",
            BenefitMultiple = 2m,
            Nra = 65
        };

        var issues = product.ValidateFields(category, 2);

        Assert.Equal("product_option", issues[0].Field);
        Assert.Equal(
            "Must be one of: Core, Restricted Option.",
            issues[0].Message);
        Assert.Equal("product_option", issues[1].Field);
        Assert.Equal(
            "Unrecognised product option ('Unlisted Option') — cannot determine the maximum cover cap. Must be one of: Core, Restricted Option.",
            issues[1].Message);
    }

    [Fact]
    public void ValidationPreservesSourceRuleOrderAndMessages()
    {
        var product = CreateProduct();
        var category = new CiCategory(
            "Core",
            "Multiple",
            "No")
        {
            BenefitMultiple = 11m,
            MaximumCoverAmount = 1000001m,
            Nra = 54,
            DeferredRetirals = true,
            DeferredRetirementAge = 53
        };

        var issues = product.ValidateFields(category, 1);

        Assert.Collection(
            issues,
            issue =>
            {
                Assert.Equal("benefit_multiple", issue.Field);
                Assert.Equal("Must be between 0 and 5.", issue.Message);
            },
            issue =>
            {
                Assert.Equal("maximum_cover_amount", issue.Field);
                Assert.Equal(
                    "Maximum cover amount must not exceed 1,000,000.",
                    issue.Message);
            },
            issue =>
            {
                Assert.Equal("nra", issue.Field);
                Assert.Equal(
                    "NRA must be one of: 55, 60, 65, Custom.",
                    issue.Message);
            },
            issue =>
            {
                Assert.Equal("deferred_retirement_age", issue.Field);
                Assert.Equal("Must be >= NRA.", issue.Message);
            });
    }

    private static Ci CreateProduct()
    {
        var referenceData = new ReferenceData();
        return new Ci(
            new CategoryMasterData(referenceData),
            new FieldDefaults(referenceData));
    }

    private sealed class ReferenceData :
        ICategoryReferenceData,
        IFieldDefaults
    {
        public IReadOnlyList<CategoryFieldReference> GetFields() =>
        [
            Field("product_option", "Product option", "Benefit structure", "text"),
            Field("cover_type", "Cover type", "Benefit structure", "text",
                defaultValue: "Multiple"),
            Field("benefit_multiple", "Benefit multiple", "Benefit structure",
                "num", "float"),
            Field("maximum_cover_amount", "Maximum cover amount", "Cover amounts",
                "num", "float", CiVariants.Accelerator),
            Field("maximum_cover_amount", "Maximum cover amount", "Cover amounts",
                "num", "float", CiVariants.Standalone),
            Field("include_orb", "Include ORB", "Benefit structure", "text",
                defaultValue: "No"),
            Field("nra", "NRA", "NRA", "num", "int"),
            Field("deferred_retirals", "Deferred retirals", "NRA", "bool"),
            Field("deferred_retirement_age", "Deferred retirement age", "NRA",
                "num", "int"),
            Field("include_conversion_option", "Include conversion option",
                "Additional selections", "bool"),
            Field("reinstatement_of_gla_cover", "Reinstatement of GLA cover",
                "Additional selections", "bool"),
            Field("reinstatement_period", "Reinstatement period",
                "Additional selections", "text", variant: CiVariants.Standalone),
            Field("reinstatement_period", "Reinstatement period",
                "Additional selections", "text", variant: CiVariants.Accelerator),
            Field("cover_to_continue", "Cover to continue",
                "Additional selections", "bool", variant: CiVariants.Accelerator)
        ];

        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];

        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() =>
        [
            new("CI_PRODUCT_OPTIONS", "Core", 0),
            new("CI_PRODUCT_OPTIONS", "Restricted Option", 1,
                AllowsConversion: false),
            new("COVER_TYPES_STD", "Multiple", 0),
            new("COVER_TYPES_STD", "Age Bands", 1),
            new("INCLUDE_ORB", "No", 0),
            new("INCLUDE_ORB", "ORB", 1),
            new("NRA_CHOICES", "55", 0),
            new("NRA_CHOICES", "60", 1),
            new("NRA_CHOICES", "65", 2),
            new("NRA_CHOICES", "Custom", 3),
            new("DEFERRED_NRA_CHOICES", "65", 0),
            new("DEFERRED_NRA_CHOICES", "70", 1),
            new("CI_REINSTATEMENT_SA", "30 days", 0),
            new("CI_REINSTATEMENT_SA", "90 days", 1),
            new("CI_REINSTATEMENT_ACC", "30 days", 0),
            new("CI_REINSTATEMENT_ACC", "90 days", 1),
            new("CI_REINSTATEMENT_ACC", "12 months", 2)
        ];

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() =>
        [
            new("BENEFIT_MULTIPLE_MAX", "CI", "5", null),
            new("CI_MAX_COVER", "Core", "1000000", null),
            new("CI_MAX_COVER", "Restricted Option", "2000000", null)
        ];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];

        public IReadOnlyList<FieldDefaultRecord> GetDefaults() =>
        [
            new("CI", "maximum_cover_amount", CiVariants.Standalone,
                "1750000", "num"),
            new("CI", "maximum_cover_amount", CiVariants.Accelerator,
                "1750000", "num"),
            new("CI", "reinstatement_period", CiVariants.Standalone,
                "30 days", "text"),
            new("CI", "reinstatement_period", CiVariants.Accelerator,
                "30 days", "text")
        ];

        private static CategoryFieldReference Field(
            string key,
            string label,
            string section,
            string kind,
            string? numType = null,
            string? variant = null,
            string? defaultValue = null) =>
            new()
            {
                ProductCode = "CI",
                ProductLabel = "Critical Illness",
                Variant = variant,
                FieldKey = key,
                Label = label,
                Section = section,
                Kind = kind,
                NumType = numType,
                Default = defaultValue
            };
    }
}
