#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Products;

public sealed class AccidentalDeathTests
{
    [Fact]
    public void ProductMetadataUsesReferenceOptionsAndPythonDefaults()
    {
        var product = CreateProduct();
        var category = Assert.IsType<AccidentalDeathCategory>(product.New());
        var fields = product.Fields;

        Assert.Equal("Accidental Death", product.Code);
        Assert.Equal("Accidental Death", product.Name);
        Assert.Equal("", category.CategoryName);
        Assert.Equal("Multiple", category.CoverType);
        Assert.Null(category.BenefitMultiple);
        Assert.Null(category.MaximumCover);
        Assert.Equal(
            ["Multiple", "Age Bands", "Cover in member data"],
            fields[0].Choices);
        Assert.Equal("Cover type", fields[0].Label);
        Assert.Equal("Benefit structure", fields[0].Section);
        Assert.Equal("num", fields[1].Kind);
        Assert.Equal("float", fields[1].NumType);
        Assert.Equal("Maximum cover", fields[2].Label);
        Assert.Equal("Cover amounts", fields[2].Section);
        Assert.True(fields[1].IsEnabled(category));
        Assert.False(fields[1].IsEnabled(new AccidentalDeathCategory
        {
            CoverType = "Age Bands"
        }));
    }

    [Fact]
    public void NewLeavesOptionalNumbersEmptyWhileNewForAppliesDefaults()
    {
        var product = CreateProduct();

        var blank = Assert.IsType<AccidentalDeathCategory>(product.New());
        var populated = Assert.IsType<AccidentalDeathCategory>(product.NewFor());

        Assert.Null(blank.BenefitMultiple);
        Assert.Null(blank.MaximumCover);
        Assert.Equal(2m, populated.BenefitMultiple);
        Assert.Equal(50000000m, populated.MaximumCover);
        Assert.Equal("Multiple", populated.CoverType);
    }

    [Fact]
    public void TileConversionUsesPythonStringDefaultsAndNumericCoercion()
    {
        var product = CreateProduct();
        var mapped = Assert.IsType<AccidentalDeathCategory>(product.FromTile(
            new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["category_name"] = ProductFieldValue.FromBoolean(false),
                ["cover_type"] = ProductFieldValue.FromText(""),
                ["benefit_multiple"] = ProductFieldValue.FromText("3.5"),
                ["maximum_cover"] = ProductFieldValue.FromText("R 1,000.50")
            }));

        Assert.Equal("False", mapped.CategoryName);
        Assert.Equal("Multiple", mapped.CoverType);
        Assert.Equal(3.5m, mapped.BenefitMultiple);
        Assert.Equal(1000.5m, mapped.MaximumCover);

        var nulls = Assert.IsType<AccidentalDeathCategory>(product.FromTile(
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

        var missing = Assert.IsType<AccidentalDeathCategory>(
            product.FromTile(new Dictionary<string, ProductFieldValue?>()));
        Assert.Equal("", missing.CategoryName);
        Assert.Equal("Multiple", missing.CoverType);
    }

    [Fact]
    public void ValidationUsesChoiceListAndMasterDataMultipleMaximum()
    {
        var product = CreateProduct();
        var category = new AccidentalDeathCategory
        {
            CoverType = "Multiple",
            BenefitMultiple = 6m
        };

        var issue = Assert.Single(product.ValidateFields(category, 4));
        Assert.Equal("benefit_multiple", issue.Field);
        Assert.Equal("Must be between 0 and 5.", issue.Message);
        Assert.Equal(4, issue.Index);

        category.BenefitMultiple = 5m;
        Assert.Empty(product.ValidateFields(category, 4));

        category.CoverType = "Age Bands";
        category.BenefitMultiple = 20m;
        Assert.Empty(product.ValidateFields(category, 4));
    }

    [Fact]
    public void ValidationReportsInvalidChoiceAndMissingActiveMultiple()
    {
        var product = CreateProduct();
        var invalidChoice = Assert.Single(product.ValidateFields(
            new AccidentalDeathCategory { CoverType = "unknown" },
            2));
        Assert.Equal("cover_type", invalidChoice.Field);
        Assert.Equal(
            "Must be one of: Multiple, Age Bands, Cover in member data.",
            invalidChoice.Message);

        var missingMultiple = Assert.Single(product.ValidateFields(
            new AccidentalDeathCategory { BenefitMultiple = null },
            2));
        Assert.Equal("benefit_multiple", missingMultiple.Field);
        Assert.Equal("Required when cover type is Multiple.", missingMultiple.Message);
    }

    [Fact]
    public void MaximumCoverCapUsesMasterDataAndPreservesSoftWarning()
    {
        var softProduct = CreateProduct(softCap: true);
        var category = new AccidentalDeathCategory
        {
            BenefitMultiple = 2m,
            MaximumCover = 60000000m
        };

        var warning = Assert.Single(softProduct.ValidateFields(category, 1));
        Assert.Equal("maximum_cover", warning.Field);
        Assert.Equal(
            "Above the usual maximum of 50,000,000 — non-standard, confirm before pricing.",
            warning.Message);
        Assert.Equal(ValidationSeverity.Warning, warning.Severity);

        var hardProduct = CreateProduct(softCap: false);
        var error = Assert.Single(hardProduct.ValidateFields(category, 1));
        Assert.Equal("Maximum cover must not exceed 50,000,000.", error.Message);
        Assert.Equal(ValidationSeverity.Error, error.Severity);
    }

    private static AccidentalDeath CreateProduct(bool softCap = false) =>
        new(new CategoryMasterData(new ReferenceData(softCap)));

    private sealed class ReferenceData(bool softCap) : ICategoryReferenceData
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
            new("BENEFIT_MULTIPLE_MAX", "Accidental Death", "5", null),
            new(
                "MAX_COVER_CAP",
                "Accidental Death",
                "50000000",
                softCap ? "true" : "false")
        ];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];
    }
}
