#nullable enable

using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Products;

public sealed class TerminalIllnessTests
{
    [Fact]
    public void ProductMetadataUsesReferenceDataAndNewForDefaults()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<TerminalIllnessCategory>(product.New());
        var populated = Assert.IsType<TerminalIllnessCategory>(product.NewFor());

        Assert.Equal("Terminal Illness Cover", product.Code);
        Assert.Equal("Terminal Illness Cover", product.Name);
        Assert.Equal("Set equal to GLA Cover", blank.CoverType);
        Assert.Null(blank.BenefitMultiple);
        Assert.Null(blank.MaximumCover);
        Assert.False(blank.FirstYearOfCover);
        Assert.False(blank.SpreadInitialYearCost);
        Assert.False(blank.InitialYearCostSpreadAlready);
        Assert.Equal(2m, populated.BenefitMultiple);
        Assert.Equal(45000000m, populated.MaximumCover);
        Assert.Equal(
            [
                "cover_type",
                "benefit_multiple",
                "maximum_cover",
                "first_year_of_cover",
                "spread_initial_year_cost",
                "initial_year_cost_spread_already"
            ],
            product.Fields.Select(field => field.Key));
        Assert.Equal(
            ["Set equal to GLA Cover", "Multiple", "Cover in member data"],
            product.Fields.Single(field => field.Key == "cover_type").Choices);
        Assert.Equal("Benefit structure", product.Fields[0].Section);
    }

    [Fact]
    public void BenefitMultipleIsEnabledOnlyForMultipleCover()
    {
        var product = CreateProduct();
        var field = product.Fields.Single(spec => spec.Key == "benefit_multiple");

        Assert.True(field.IsEnabled(new TerminalIllnessCategory
        {
            CoverType = "Multiple"
        }));
        Assert.False(field.IsEnabled(new TerminalIllnessCategory
        {
            CoverType = "Set equal to GLA Cover"
        }));
        Assert.False(field.IsEnabled(new TerminalIllnessCategory
        {
            CoverType = "Cover in member data"
        }));
    }

    [Fact]
    public void TileConversionUsesPythonStringificationFalseyFallbackAndCoercion()
    {
        var product = CreateProduct();
        var converted = product.FromTile(new TerminalIllnessTile
        {
            HasCategoryName = true,
            CategoryName = ProductFieldValue.FromBoolean(false),
            Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["cover_type"] = ProductFieldValue.FromInteger(0),
                ["benefit_multiple"] = ProductFieldValue.FromText("1.5"),
                ["maximum_cover"] = ProductFieldValue.FromText("R 45,000,000"),
                ["first_year_of_cover"] = ProductFieldValue.FromText("yes"),
                ["spread_initial_year_cost"] = ProductFieldValue.FromInteger(1),
                ["initial_year_cost_spread_already"] = ProductFieldValue.FromText("no")
            }
        });

        Assert.Equal("False", converted.CategoryName);
        Assert.Equal("Set equal to GLA Cover", converted.CoverType);
        Assert.Equal(1.5m, converted.BenefitMultiple);
        Assert.Equal(45000000m, converted.MaximumCover);
        Assert.True(converted.FirstYearOfCover);
        Assert.True(converted.SpreadInitialYearCost);
        Assert.False(converted.InitialYearCostSpreadAlready);

        var missing = product.FromTile(new TerminalIllnessTile());
        Assert.Equal("", missing.CategoryName);
        Assert.Equal("Set equal to GLA Cover", missing.CoverType);
        Assert.Null(missing.BenefitMultiple);
        Assert.False(missing.FirstYearOfCover);

        var explicitNull = Assert.IsType<TerminalIllnessCategory>(product.FromTile(
            new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["category_name"] = null
            }));
        Assert.Equal("None", explicitNull.CategoryName);
    }

    [Fact]
    public void ValidationPreservesChoiceBenefitAndMaximumCoverRules()
    {
        var product = CreateProduct();
        var category = new TerminalIllnessCategory
        {
            CoverType = "Invalid"
        };

        var capIssue = Assert.Single(product.ValidateFields(category, 3));
        Assert.Equal("cover_type", capIssue.Field);
        Assert.Equal(
            "Must be one of: Set equal to GLA Cover, Multiple, Cover in member data.",
            capIssue.Message);

        var overCap = Assert.Single(product.ValidateFields(new TerminalIllnessCategory
        {
            MaximumCover = 45000001m
        }, 3));
        Assert.Equal("maximum_cover", overCap.Field);
        Assert.Equal("Maximum cover must not exceed 45,000,000.", overCap.Message);
        Assert.Equal(ValidationSeverity.Error, overCap.Severity);

        var benefitIssue = Assert.Single(product.ValidateFields(
            new TerminalIllnessCategory
            {
                CoverType = "Multiple",
                BenefitMultiple = 11m
            },
            3));
        Assert.Equal("benefit_multiple", benefitIssue.Field);
        Assert.Equal("Must be between 0 and 10.", benefitIssue.Message);
    }

    private static TerminalIllness CreateProduct() =>
        new(new CategoryMasterData(new ReferenceData()));

    private sealed class ReferenceData : ICategoryReferenceData
    {
        public IReadOnlyList<CategoryFieldReference> GetFields() =>
        [
            Field("cover_type", "Cover type", "Benefit structure", "text"),
            Field("benefit_multiple", "Benefit multiple", "Benefit structure", "num", "2"),
            Field("maximum_cover", "Maximum cover", "Cover amounts", "num", "45000000"),
            Field("first_year_of_cover", "First year of cover", "Additional selections", "bool"),
            Field("spread_initial_year_cost", "Spread initial-year cost", "Additional selections", "bool"),
            Field("initial_year_cost_spread_already", "Initial-year cost already spread", "Additional selections", "bool")
        ];

        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];

        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() =>
        [
            new("COVER_TYPES_TIC", "Set equal to GLA Cover", 0),
            new("COVER_TYPES_TIC", "Multiple", 1),
            new("COVER_TYPES_TIC", "Cover in member data", 2)
        ];

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() =>
        [
            new("BENEFIT_MULTIPLE_MAX", "Terminal Illness Cover", "10", null),
            new("MAX_COVER_CAP", "Terminal Illness Cover", "45000000", "false")
        ];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];

        private static CategoryFieldReference Field(
            string key,
            string label,
            string section,
            string kind,
            string? defaultValue = null) =>
            new()
            {
                ProductCode = "Terminal Illness Cover",
                ProductLabel = "Terminal Illness Cover",
                FieldKey = key,
                Label = label,
                Section = section,
                Kind = kind,
                NumType = key is "benefit_multiple" or "maximum_cover"
                    ? "float"
                    : null,
                Default = defaultValue
            };
    }
}
