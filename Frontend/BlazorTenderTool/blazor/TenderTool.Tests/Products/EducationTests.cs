#nullable enable

using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Products;

public sealed class EducationTests
{
    [Fact]
    public void VariantsExposeSourceLabelsBasesAndVariantSpecificFields()
    {
        var product = CreateProduct();

        Assert.Equal("Education", product.Code);
        Assert.Equal("Education", product.Name);
        Assert.Equal(EducationVariants.Eac, product.DefaultVariant());
        Assert.Equal("Educate a Child", product.VariantLabel(EducationVariants.Eac));
        Assert.Equal("Education Guardian", product.VariantLabel(EducationVariants.Guardian));
        Assert.Equal("Multiple", product.BasisFor(EducationVariants.Eac));
        Assert.Equal("Guardian", product.BasisFor(EducationVariants.Guardian));

        var eacFields = product.FieldsFor(EducationVariants.Eac);
        var guardianFields = product.FieldsFor(EducationVariants.Guardian);
        Assert.Contains(eacFields, field => field.Key == "benefit_multiple");
        Assert.Contains(eacFields, field => field.Key == "maximum_cover");
        Assert.DoesNotContain(guardianFields, field => field.Key == "benefit_multiple");
        Assert.DoesNotContain(guardianFields, field => field.Key == "maximum_cover");
        Assert.Equal(
            ["Multiple", "Cover in member data"],
            eacFields.Single(field => field.Key == "cover_type").Choices);
        Assert.Equal(
            ["Guardian"],
            guardianFields.Single(field => field.Key == "cover_type").Choices);

        var deferredAge = product.Fields.Single(
            field => field.Key == "deferred_retirement_age");
        Assert.True(deferredAge.IsEnabled(new EducationCategory
        {
            DeferredRetirals = true
        }));
        Assert.False(deferredAge.IsEnabled(new EducationCategory
        {
            DeferredRetirals = false
        }));
        Assert.Contains(
            product.VisibleRows(
                new EducationCategory { DeferredRetirals = false },
                EducationVariants.Eac),
            field => field.Key == "deferred_retirement_age");
    }

    [Fact]
    public void NewLeavesValuesBlankAndNewForAppliesVariantDefaults()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<EducationCategory>(product.New());
        var eac = Assert.IsType<EducationCategory>(product.NewFor());
        var guardian = Assert.IsType<EducationCategory>(
            product.NewFor(EducationVariants.Guardian));

        Assert.Equal(EducationVariants.Eac, blank.Variant);
        Assert.Equal("Multiple", blank.CoverType);
        Assert.Null(blank.BenefitMultiple);
        Assert.Null(blank.MaximumCover);
        Assert.Null(blank.Nra);
        Assert.Null(blank.DeferredRetirementAge);

        Assert.Equal(EducationVariants.Eac, eac.Variant);
        Assert.Equal("Multiple", eac.CoverType);
        Assert.Equal(2m, eac.BenefitMultiple);
        Assert.Equal(1750000m, eac.MaximumCover);
        Assert.Equal(65, eac.Nra);
        Assert.Equal(70, eac.DeferredRetirementAge);

        Assert.Equal(EducationVariants.Guardian, guardian.Variant);
        Assert.Equal("Guardian", guardian.CoverType);
        Assert.Null(guardian.BenefitMultiple);
        Assert.Null(guardian.MaximumCover);
        Assert.Equal(65, guardian.Nra);
        Assert.Equal(70, guardian.DeferredRetirementAge);
        Assert.Equal("Guardian", guardian.Basis);
    }

    [Fact]
    public void TileConversionUsesVariantSelectorsAndPythonCompatibleFallbacks()
    {
        var product = CreateProduct();
        var category = product.FromTile(new EducationTile
        {
            CategoryName = ProductFieldValue.FromText("Staff"),
            Selection = new ProductVariantTile
            {
                CiType = ProductFieldValue.FromText("Education Guardian"),
                Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
                {
                    ["cover_type"] = ProductFieldValue.FromText(""),
                    ["benefit_multiple"] = ProductFieldValue.FromText("1.5"),
                    ["maximum_cover"] = ProductFieldValue.FromNumber(2000000m),
                    ["nra"] = ProductFieldValue.FromNumber(64.5m),
                    ["deferred_retirals"] = ProductFieldValue.FromText("yes"),
                    ["deferred_retirement_age"] = ProductFieldValue.FromText("69.5"),
                    ["include_cover_to_continue"] = ProductFieldValue.FromNumber(1m)
                }
            }
        });

        Assert.Equal("Staff", category.CategoryName);
        Assert.Equal(EducationVariants.Guardian, category.Variant);
        Assert.Equal("Guardian", category.CoverType);
        Assert.Equal(1.5m, category.BenefitMultiple);
        Assert.Equal(2000000m, category.MaximumCover);
        Assert.Equal(64.5m, category.Nra);
        Assert.True(category.DeferredRetirals);
        Assert.Equal(70, category.DeferredRetirementAge);
        Assert.True(category.IncludeCoverToContinue);

        var eac = product.FromTile(new EducationTile
        {
            Selection = new ProductVariantTile
            {
                Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
                {
                    ["basis"] = ProductFieldValue.FromText("Educate a Child"),
                    ["cover_type"] = ProductFieldValue.FromText("")
                }
            }
        });
        Assert.Equal(EducationVariants.Eac, eac.Variant);
        Assert.Equal("Multiple", eac.CoverType);
    }

    [Fact]
    public void ValidationUsesMasterDataChoicesCapsAndSharedNraRules()
    {
        var product = CreateProduct();
        var eac = new EducationCategory
        {
            Variant = EducationVariants.Eac,
            CoverType = "Multiple",
            BenefitMultiple = 2.5m,
            MaximumCover = 21000000m,
            Nra = 50,
            DeferredRetirals = true,
            DeferredRetirementAge = 49
        };

        var issues = product.ValidateFields(eac, 3);

        Assert.Collection(
            issues,
            multiple =>
            {
                Assert.Equal("benefit_multiple", multiple.Field);
                Assert.Equal(
                    "Benefit multiple must be one of: 0.5, 1, 1.5, 2.",
                    multiple.Message);
            },
            cover =>
            {
                Assert.Equal("maximum_cover", cover.Field);
                Assert.Equal(
                    "Maximum cover must not exceed 20,000,000.",
                    cover.Message);
            },
            nra =>
            {
                Assert.Equal("nra", nra.Field);
                Assert.Equal("NRA must be one of: 55, 60, 65, Custom.", nra.Message);
            },
            age =>
            {
                Assert.Equal("deferred_retirement_age", age.Field);
                Assert.Equal("Must be >= NRA.", age.Message);
            });

        eac.CoverType = "Cover in member data";
        eac.BenefitMultiple = 99m;
        eac.MaximumCover = 100000m;
        eac.Nra = 60;
        eac.DeferredRetirals = false;
        Assert.Empty(product.ValidateFields(eac, 3));
    }

    [Fact]
    public void EditableNraPreservesTextAndClearsPreviousRepresentation()
    {
        var product = CreateProduct();
        var category = new EducationCategory
        {
            Variant = EducationVariants.Guardian,
            DeferredRetirals = true,
            DeferredRetirementAge = 60
        };

        category.SetFieldValue("nra", ProductFieldValue.FromText("Custom"));
        Assert.True(category.TryGetFieldValue("nra", out var custom));
        Assert.Equal(ProductFieldValue.FromText("Custom"), custom);
        Assert.Empty(product.ValidateFields(category, 0));

        category.SetFieldValue("nra", ProductFieldValue.FromNumber(65m));
        Assert.True(category.TryGetFieldValue("nra", out var numeric));
        Assert.Equal(ProductFieldValue.FromNumber(65m), numeric);
        Assert.Contains(product.ValidateFields(category, 0),
            issue => issue.Field == "deferred_retirement_age");

        category.SetFieldValue("nra", null);
        Assert.True(category.TryGetFieldValue("nra", out var blank));
        Assert.Null(blank);
        Assert.Contains(product.ValidateFields(category, 0),
            issue => issue.Field == "nra");
    }

    [Fact]
    public void GuardianSkipsEacOnlyRulesButKeepsNraAndDeferredValidation()
    {
        var product = CreateProduct();
        var guardian = new EducationCategory
        {
            Variant = EducationVariants.Guardian,
            CoverType = "Guardian",
            BenefitMultiple = 99m,
            MaximumCover = 50000000m,
            Nra = 60,
            DeferredRetirals = true,
            DeferredRetirementAge = 50
        };

        var issue = Assert.Single(product.ValidateFields(guardian, 1));
        Assert.Equal("deferred_retirement_age", issue.Field);
        Assert.Equal("Must be >= NRA.", issue.Message);
    }

    [Fact]
    public void FieldDefaultsAndDropdownsComeFromInjectedReferenceData()
    {
        var product = CreateProduct();

        Assert.Equal(
            ["Multiple", "Cover in member data"],
            product.FieldsFor(EducationVariants.Eac)
                .Single(field => field.Key == "cover_type")
                .Choices);
        Assert.Equal(
            ["0.5", "1", "1.5", "2"],
            product.Fields.Single(field => field.Key == "benefit_multiple").Choices);
        Assert.Equal(
            ["55", "60", "65", "Custom"],
            product.Fields.Single(field => field.Key == "nra").Choices);
        Assert.True(product.Fields.Single(field => field.Key == "nra").Editable);
    }

    private static Education CreateProduct()
    {
        var referenceData = new TestReferenceData();
        var defaults = new TestFieldDefaults(
        [
            new("Education", "benefit_multiple", "eac", "2", "num"),
            new("Education", "maximum_cover", "eac", "1750000", "num"),
            new("Education", "nra", "eac", "65", "num"),
            new("Education", "deferred_retirement_age", "eac", "70", "num")
        ]);
        return new Education(
            new CategoryMasterData(referenceData),
            new FieldDefaults(defaults));
    }

    private sealed class TestReferenceData : ICategoryReferenceData
    {
        public IReadOnlyList<CategoryFieldReference> GetFields() => [];

        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];

        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() =>
        [
            new("COVER_TYPES_EAC", "Multiple", 0),
            new("COVER_TYPES_EAC", "Cover in member data", 1),
            new("COVER_TYPES_GUARDIAN", "Guardian", 0),
            new("EDU_BENEFIT_MULTIPLES", "0.5", 0),
            new("EDU_BENEFIT_MULTIPLES", "1", 1),
            new("EDU_BENEFIT_MULTIPLES", "1.5", 2),
            new("EDU_BENEFIT_MULTIPLES", "2", 3),
            new("NRA_CHOICES", "55", 0),
            new("NRA_CHOICES", "60", 1),
            new("NRA_CHOICES", "65", 2),
            new("NRA_CHOICES", "Custom", 3),
            new("DEFERRED_NRA_CHOICES", "60", 0),
            new("DEFERRED_NRA_CHOICES", "65", 1),
            new("DEFERRED_NRA_CHOICES", "70", 2),
            new("DEFERRED_NRA_CHOICES", "75", 3),
            new("DEFERRED_NRA_CHOICES", "99", 4)
        ];

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() =>
        [
            new("MAX_COVER_CAP", "Education", "20000000", "false")
        ];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];
    }

    private sealed class TestFieldDefaults(
        IReadOnlyList<FieldDefaultRecord> rows) : IFieldDefaults
    {
        public IReadOnlyList<FieldDefaultRecord> GetDefaults() => rows;
    }
}
