#nullable enable

using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Products;

public sealed class DismembermentTests
{
    [Fact]
    public void ProductMetadataUsesReferenceOptionsAndFieldDefaults()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<DismembermentCategory>(product.New());
        var populated = Assert.IsType<DismembermentCategory>(product.NewFor());

        Assert.Equal("Dismemberment", product.Code);
        Assert.Equal("Dismemberment", product.Name);
        Assert.False(product.HasVariants());
        Assert.Equal("", blank.CategoryName);
        Assert.Equal("Multiple", blank.CoverType);
        Assert.Null(blank.BenefitMultiple);
        Assert.Null(blank.MaximumCover);
        Assert.Equal(2m, populated.BenefitMultiple);
        Assert.Equal(5000000m, populated.MaximumCover);
        Assert.Equal(
            ["Multiple", "Age Bands", "Cover in member data"],
            product.Fields[0].Choices);
        Assert.Equal(
            ["cover_type", "benefit_multiple", "maximum_cover"],
            product.Fields.Select(field => field.Key));
        Assert.Equal("Cover type", product.Fields[0].Label);
        Assert.Equal("Benefit structure", product.Fields[0].Section);
        Assert.Equal("num", product.Fields[1].Kind);
        Assert.Equal("float", product.Fields[1].NumType);
        Assert.Equal("Maximum cover", product.Fields[2].Label);
        Assert.Equal("Cover amounts", product.Fields[2].Section);
        Assert.True(product.Fields[1].IsEnabled(blank));
        Assert.False(product.Fields[1].IsEnabled(new DismembermentCategory
        {
            CoverType = "Age Bands"
        }));
        Assert.False(product.Fields[1].IsEnabled(new DismembermentCategory
        {
            CoverType = "Cover in member data"
        }));
    }

    [Fact]
    public void TileConversionPreservesPythonStringificationTruthinessAndNumbers()
    {
        var product = CreateProduct();
        var converted = product.FromTile(new DismembermentTile
        {
            HasCategoryName = true,
            CategoryName = ProductFieldValue.FromBoolean(false),
            Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["cover_type"] = ProductFieldValue.FromText("Age Bands"),
                ["benefit_multiple"] = ProductFieldValue.FromText("1.5"),
                ["maximum_cover"] = ProductFieldValue.FromText("R 2,000.25")
            }
        });

        Assert.Equal("False", converted.CategoryName);
        Assert.Equal("Age Bands", converted.CoverType);
        Assert.Equal(1.5m, converted.BenefitMultiple);
        Assert.Equal(2000.25m, converted.MaximumCover);

        var falsey = product.FromTile(new DismembermentTile
        {
            HasCategoryName = true,
            CategoryName = ProductFieldValue.FromText(null),
            Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["cover_type"] = ProductFieldValue.FromInteger(0),
                ["benefit_multiple"] = null,
                ["maximum_cover"] = null
            }
        });
        Assert.Equal("None", falsey.CategoryName);
        Assert.Equal("Multiple", falsey.CoverType);
        Assert.Null(falsey.BenefitMultiple);
        Assert.Null(falsey.MaximumCover);

        var missing = Assert.IsType<DismembermentCategory>(
            product.FromTile(new Dictionary<string, ProductFieldValue?>()));
        Assert.Equal("", missing.CategoryName);
        Assert.Equal("Multiple", missing.CoverType);
        Assert.Null(missing.BenefitMultiple);
        Assert.Null(missing.MaximumCover);

        var emptyFields = product.FromTile(new DismembermentTile
        {
            Fields = null
        });
        Assert.Equal("Multiple", emptyFields.CoverType);
        Assert.Null(emptyFields.BenefitMultiple);
        Assert.Null(emptyFields.MaximumCover);
    }

    [Fact]
    public void ValidationPreservesOrderMessagesAndMultipleCoverTypeBehavior()
    {
        var product = CreateProduct();
        var missingMultiple = product.ValidateFields(
            new DismembermentCategory { CoverType = "Multiple" },
            4);

        var required = Assert.Single(missingMultiple);
        Assert.Equal("benefit_multiple", required.Field);
        Assert.Equal("Required when cover type is Multiple.", required.Message);
        Assert.Equal(4, required.Index);

        var outOfRange = product.ValidateFields(
            new DismembermentCategory
            {
                CoverType = "Multiple",
                BenefitMultiple = 2.5m
            },
            3);
        var range = Assert.Single(outOfRange);
        Assert.Equal("Must be between 0 and 2.", range.Message);

        Assert.Empty(product.ValidateFields(
            new DismembermentCategory
            {
                CoverType = "Age Bands",
                BenefitMultiple = 20m
            },
            3));
    }

    [Fact]
    public void ValidationChecksChoicesBeforeHardAndSoftMaximumCoverCaps()
    {
        var hardCapProduct = CreateProduct();
        var hardIssues = hardCapProduct.ValidateFields(
            new DismembermentCategory
            {
                CoverType = "unknown",
                MaximumCover = 6000000m
            },
            3);

        Assert.Collection(
            hardIssues,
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

        var softCapProduct = CreateProduct(softCoverCap: true);
        var softIssue = Assert.Single(softCapProduct.ValidateFields(
            new DismembermentCategory
            {
                CoverType = "Age Bands",
                MaximumCover = 6000000m
            },
            2));
        Assert.Equal(
            "Above the usual maximum of 5,000,000 — non-standard, confirm before pricing.",
            softIssue.Message);
        Assert.Equal(ValidationSeverity.Warning, softIssue.Severity);
    }

    private static Dismemberment CreateProduct(bool softCoverCap = false)
    {
        var referenceData = new ReferenceData(softCoverCap);
        return new Dismemberment(
            new CategoryMasterData(referenceData),
            new FieldDefaults(referenceData));
    }

    private sealed class ReferenceData(bool softCoverCap) :
        ICategoryReferenceData,
        IFieldDefaults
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
            new("BENEFIT_MULTIPLE_MAX", "Dismemberment", "2", null),
            new(
                "MAX_COVER_CAP",
                "Dismemberment",
                "5000000",
                softCoverCap ? "true" : "false")
        ];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];

        public IReadOnlyList<FieldDefaultRecord> GetDefaults() =>
        [
            new("Dismemberment", "benefit_multiple", null, "2", "num")
        ];
    }
}
