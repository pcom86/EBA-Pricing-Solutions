#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Products;

public sealed class AccidentalDisabilityTests
{
    [Fact]
    public void ProductMetadataUsesReferenceOptionsAndPythonDefaults()
    {
        var product = CreateProduct();
        var category = Assert.IsType<AccidentalDisabilityCategory>(product.New());

        Assert.Equal("Accidental Disability", product.Code);
        Assert.Equal("Accidental Disability", product.Name);
        Assert.Equal("", category.CategoryName);
        Assert.Equal("Multiple", category.CoverType);
        Assert.Null(category.BenefitMultiple);
        Assert.Null(category.MaximumCover);
        Assert.Equal(
            ["Multiple", "Age Bands", "Cover in member data"],
            product.Fields[0].Choices);
        Assert.Equal("Cover type", product.Fields[0].Label);
        Assert.Equal("Benefit structure", product.Fields[0].Section);
        Assert.Equal("num", product.Fields[1].Kind);
        Assert.Equal("float", product.Fields[1].NumType);
        Assert.Equal("Maximum cover", product.Fields[2].Label);
        Assert.Equal("Cover amounts", product.Fields[2].Section);
        Assert.True(product.Fields[1].IsEnabled(category));
        Assert.False(product.Fields[1].IsEnabled(new AccidentalDisabilityCategory
        {
            CoverType = "Age Bands"
        }));
    }

    [Fact]
    public void NewLeavesOptionalNumbersEmptyWhileNewForAppliesDefaults()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<AccidentalDisabilityCategory>(product.New());
        var populated = Assert.IsType<AccidentalDisabilityCategory>(product.NewFor());

        Assert.Null(blank.BenefitMultiple);
        Assert.Null(blank.MaximumCover);
        Assert.Equal(2m, populated.BenefitMultiple);
        Assert.Equal(5000000m, populated.MaximumCover);
        Assert.Equal("Multiple", populated.CoverType);
    }

    [Fact]
    public void TileConversionUsesPythonStringDefaultsAndNumericCoercion()
    {
        var product = CreateProduct();
        var nested = product.FromTile(new AccidentalDisabilityTile
        {
            CategoryName = ProductFieldValue.FromText("A"),
            Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["cover_type"] = ProductFieldValue.FromText("Age Bands"),
                ["benefit_multiple"] = ProductFieldValue.FromText("1.5")
            }
        });
        var nestedCategory = Assert.IsType<AccidentalDisabilityCategory>(nested);
        Assert.Equal("A", nestedCategory.CategoryName);
        Assert.Equal("Age Bands", nestedCategory.CoverType);
        Assert.Equal(1.5m, nestedCategory.BenefitMultiple);
        Assert.Null(nestedCategory.MaximumCover);

        var mapped = Assert.IsType<AccidentalDisabilityCategory>(product.FromTile(
            new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["category_name"] = ProductFieldValue.FromBoolean(false),
                ["cover_type"] = ProductFieldValue.FromText(""),
                ["benefit_multiple"] = ProductFieldValue.FromText("1.5"),
                ["maximum_cover"] = ProductFieldValue.FromText("R 2,000.25")
            }));

        Assert.Equal("False", mapped.CategoryName);
        Assert.Equal("Multiple", mapped.CoverType);
        Assert.Equal(1.5m, mapped.BenefitMultiple);
        Assert.Equal(2000.25m, mapped.MaximumCover);

        var nulls = Assert.IsType<AccidentalDisabilityCategory>(product.FromTile(
            new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["category_name"] = ProductFieldValue.FromText(null),
                ["cover_type"] = ProductFieldValue.FromInteger(0),
                ["benefit_multiple"] = null,
                ["maximum_cover"] = null
            }));
        Assert.Equal("None", nulls.CategoryName);
        Assert.Equal("Multiple", nulls.CoverType);
        Assert.Null(nulls.BenefitMultiple);
        Assert.Null(nulls.MaximumCover);

        var missing = Assert.IsType<AccidentalDisabilityCategory>(
            product.FromTile(new Dictionary<string, ProductFieldValue?>()));
        Assert.Equal("", missing.CategoryName);
        Assert.Equal("Multiple", missing.CoverType);

        var nullFields = product.FromTile(new AccidentalDisabilityTile
        {
            Fields = null
        });
        var nullFieldsCategory = Assert.IsType<AccidentalDisabilityCategory>(nullFields);
        Assert.Equal("Multiple", nullFieldsCategory.CoverType);
        Assert.Null(nullFieldsCategory.BenefitMultiple);
        Assert.Null(nullFieldsCategory.MaximumCover);
    }

    [Fact]
    public void ValidationUsesChoiceListAndMasterDataMultipleMaximum()
    {
        var product = CreateProduct();
        var category = new AccidentalDisabilityCategory
        {
            CoverType = "Multiple",
            BenefitMultiple = 3m
        };

        var issue = Assert.Single(product.ValidateFields(category, 4));
        Assert.Equal("benefit_multiple", issue.Field);
        Assert.Equal("Must be between 0 and 2.", issue.Message);
        Assert.Equal(4, issue.Index);

        category.BenefitMultiple = 2m;
        Assert.Empty(product.ValidateFields(category, 4));

        category.CoverType = "Cover in member data";
        category.BenefitMultiple = 20m;
        Assert.Empty(product.ValidateFields(category, 4));
    }

    [Fact]
    public void ValidationAppliesHardMasterDataCoverCapAndReportsChoices()
    {
        var product = CreateProduct();
        var category = new AccidentalDisabilityCategory
        {
            CoverType = "unknown",
            MaximumCover = 6000000m
        };

        var issues = product.ValidateFields(category, 3);

        Assert.Collection(
            issues,
            choice =>
            {
                Assert.Equal("cover_type", choice.Field);
                Assert.Equal(
                    "Must be one of: Multiple, Age Bands, Cover in member data.",
                    choice.Message);
            },
            cover =>
            {
                Assert.Equal("maximum_cover", cover.Field);
                Assert.Equal(
                    "Maximum cover must not exceed 5,000,000.",
                    cover.Message);
                Assert.Equal(ValidationSeverity.Error, cover.Severity);
            });
    }

    private static AccidentalDisability CreateProduct() =>
        new(new CategoryMasterData(new ReferenceData()));

    private sealed class ReferenceData : ICategoryReferenceData
    {
        public IReadOnlyList<CategoryFieldReference> GetFields() => [];

        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];

        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() =>
        [
            new("COVER_TYPES_STD", "Age Bands", 1),
            new("COVER_TYPES_STD", "Multiple", 0),
            new("COVER_TYPES_STD", "Cover in member data", 2)
        ];

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() =>
        [
            new("BENEFIT_MULTIPLE_MAX", "Accidental Disability", "2", null),
            new("MAX_COVER_CAP", "Accidental Disability", "5000000", "false")
        ];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];
    }
}
