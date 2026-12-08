#nullable enable

using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Products;

public sealed class LsdbTests
{
    [Fact]
    public void VariantsFilterFieldsAndApplyDistinctDefaults()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<LsdbCategory>(product.New());
        var standalone = Assert.IsType<LsdbCategory>(product.NewFor());
        var accelerator = Assert.IsType<LsdbCategory>(
            product.NewFor(LsdbVariants.Accelerator));

        Assert.Equal("LSDB", product.Code);
        Assert.Equal("LSDB", product.Name);
        Assert.Equal(LsdbVariants.Standalone, product.DefaultVariant());
        Assert.Equal(
            [
                new Variant(LsdbVariants.Standalone, "Standalone"),
                new Variant(LsdbVariants.Accelerator, "Accelerator")
            ],
            product.Variants);
        Assert.Equal(LsdbVariants.Standalone, blank.Variant);
        Assert.Equal("Multiple", blank.CoverType);
        Assert.Equal("No", blank.IncludeOrb);
        Assert.Equal("Own or Similar", blank.DefinitionOfDisability);
        Assert.Null(blank.BenefitMultiple);
        Assert.Null(blank.MaximumCoverAmount);
        Assert.Null(blank.Nra);
        Assert.Null(blank.WaitingPeriod);
        Assert.Equal("", blank.ReductionPeriod);
        Assert.Equal(ProductFieldValueKind.Text, blank.LsdbInstallmentPeriod?.Kind);

        Assert.Equal(LsdbVariants.Standalone, standalone.Variant);
        Assert.Equal(2m, standalone.BenefitMultiple);
        Assert.Equal(8500000m, standalone.MaximumCoverAmount);
        Assert.Equal(65, standalone.Nra);
        Assert.Equal(70, standalone.DeferredRetirementAge);
        Assert.Equal(6, standalone.WaitingPeriod);
        Assert.Equal("Income Tapering", standalone.ReductionPeriod);
        Assert.Equal(ProductFieldValueKind.Integer, standalone.LsdbInstallmentPeriod?.Kind);
        Assert.Equal(40, standalone.LsdbInstallmentPeriod?.IntegerValue);

        Assert.Equal(LsdbVariants.Accelerator, accelerator.Variant);
        Assert.Equal(3m, accelerator.BenefitMultiple);
        Assert.Equal(8500000m, accelerator.MaximumCoverAmount);
        Assert.Equal(65, accelerator.Nra);
        Assert.Equal(75, accelerator.DeferredRetirementAge);

        Assert.DoesNotContain(
            product.FieldsFor(LsdbVariants.Standalone),
            field => field.Variants?.Contains(LsdbVariants.Accelerator) == true);
        Assert.DoesNotContain(
            product.FieldsFor(LsdbVariants.Accelerator),
            field => field.Variants?.Contains(LsdbVariants.Standalone) == true);
        Assert.Equal(
            "Benefit multiple",
            product.FieldsFor(LsdbVariants.Standalone)
                .Single(field => field.Key == "benefit_multiple").Label);
        Assert.Equal(
            ["Multiple", "Age Bands", "Cover in member data"],
            product.FieldsFor(LsdbVariants.Standalone)
                .Single(field => field.Key == "cover_type").Choices);
    }

    [Fact]
    public void TileVariantInferenceUsesSourcePriorityAndFallback()
    {
        var product = CreateProduct();
        var priority = product.FromTile(new LsdbTile
        {
            Selection = new ProductVariantTile
            {
                LsdbType = ProductFieldValue.FromText("Standalone"),
                CiType = ProductFieldValue.FromText("Accelerator"),
                Variant = ProductFieldValue.FromText("Accelerator"),
                Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
                {
                    ["basis"] = ProductFieldValue.FromText("Accelerator")
                }
            }
        });
        var ciType = product.FromTile(new LsdbTile
        {
            Selection = new ProductVariantTile
            {
                LsdbType = ProductFieldValue.FromText(""),
                CiType = ProductFieldValue.FromText("Accelerator")
            }
        });
        var basis = product.FromTile(new LsdbTile
        {
            Selection = new ProductVariantTile
            {
                Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
                {
                    ["basis"] = ProductFieldValue.FromText("Accelerator")
                }
            }
        });
        var productName = product.FromTile(new LsdbTile
        {
            Selection = new ProductVariantTile
            {
                Product = ProductFieldValue.FromText("Family Accelerator")
            }
        });
        var fallback = product.FromTile(new LsdbTile());

        Assert.Equal(LsdbVariants.Standalone, priority.Variant);
        Assert.Equal(LsdbVariants.Accelerator, ciType.Variant);
        Assert.Equal(LsdbVariants.Accelerator, basis.Variant);
        Assert.Equal(LsdbVariants.Accelerator, productName.Variant);
        Assert.Equal(LsdbVariants.Standalone, fallback.Variant);

        var unknown = product.FromTile(new LsdbTile
        {
            Selection = new ProductVariantTile
            {
                LsdbType = ProductFieldValue.FromText("Future option"),
                CiType = ProductFieldValue.FromText("Accelerator")
            }
        });
        Assert.Equal("future option", unknown.Variant);
    }

    [Fact]
    public void TileConversionUsesPythonDefaultsAndCoercion()
    {
        var product = CreateProduct();
        var converted = product.FromTile(new LsdbTile
        {
            HasCategoryName = true,
            CategoryName = ProductFieldValue.FromBoolean(false),
            Selection = new ProductVariantTile
            {
                Variant = ProductFieldValue.FromText("Accelerator"),
                Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
                {
                    ["cover_type"] = ProductFieldValue.FromInteger(0),
                    ["benefit_multiple"] = ProductFieldValue.FromText("3.5"),
                    ["maximum_cover_amount"] = ProductFieldValue.FromText("R 9,000,000"),
                    ["cover_net_of_tax"] = ProductFieldValue.FromText("yes"),
                    ["include_orb"] = ProductFieldValue.FromText(null),
                    ["nra"] = ProductFieldValue.FromNumber(64.5m),
                    ["deferred_retirals"] = ProductFieldValue.FromBoolean(true),
                    ["deferred_retirement_age"] = ProductFieldValue.FromText("69.5"),
                    ["include_conversion_option"] = ProductFieldValue.FromInteger(1),
                    ["definition_of_disability"] = ProductFieldValue.FromInteger(0),
                    ["waiting_period"] = ProductFieldValue.FromNumber(6.5m),
                    ["reduction_period"] = ProductFieldValue.FromBoolean(false),
                    ["include_installments"] = ProductFieldValue.FromText("no"),
                    ["lsdb_installment_period"] = ProductFieldValue.FromInteger(40),
                    ["allow_backdating"] = ProductFieldValue.FromText("true")
                }
            }
        });

        Assert.Equal("False", converted.CategoryName);
        Assert.Equal(LsdbVariants.Accelerator, converted.Variant);
        Assert.Equal("Multiple", converted.CoverType);
        Assert.Equal(3.5m, converted.BenefitMultiple);
        Assert.Equal(9000000m, converted.MaximumCoverAmount);
        Assert.True(converted.CoverNetOfTax);
        Assert.Equal("No", converted.IncludeOrb);
        Assert.Equal(64.5m, converted.Nra);
        Assert.True(converted.DeferredRetirals);
        Assert.Equal(70, converted.DeferredRetirementAge);
        Assert.True(converted.IncludeConversionOption);
        Assert.Equal("Own or Similar", converted.DefinitionOfDisability);
        Assert.Equal(6, converted.WaitingPeriod);
        Assert.Equal("", converted.ReductionPeriod);
        Assert.False(converted.IncludeInstallments);
        Assert.Equal(
            ProductFieldValue.FromText("40"),
            converted.LsdbInstallmentPeriod);
        Assert.True(converted.AllowBackdating);

        var missing = product.FromTile(new LsdbTile());
        Assert.Equal("", missing.CategoryName);
        Assert.Equal(LsdbVariants.Standalone, missing.Variant);
        Assert.Equal("Multiple", missing.CoverType);
        Assert.Equal("No", missing.IncludeOrb);
        Assert.Equal("Own or Similar", missing.DefinitionOfDisability);
    }

    [Fact]
    public void ValidationUsesVariantChoicesCapsAndRetirementRulesInOrder()
    {
        var product = CreateProduct(softCoverCap: true);
        var category = new LsdbCategory(
            LsdbVariants.Accelerator,
            "Multiple",
            "No",
            "Own or Similar")
        {
            BenefitMultiple = 6m,
            MaximumCoverAmount = 9000000m,
            IncludeOrb = "No",
            Nra = 54,
            DeferredRetirals = true,
            DeferredRetirementAge = 53,
            DefinitionOfDisability = "Own or Similar",
            WaitingPeriod = 999,
            ReductionPeriod = "Income Tapering",
            IncludeInstallments = true,
            LsdbInstallmentPeriod = ProductFieldValue.FromText("999")
        };

        var issues = product.ValidateFields(category, 4);

        Assert.Collection(
            issues,
            issue =>
            {
                Assert.Equal("lsdb_installment_period", issue.Field);
                Assert.Equal("Must be one of: 20, 40, 60.", issue.Message);
            },
            issue =>
            {
                Assert.Equal("benefit_multiple", issue.Field);
                Assert.Equal("Must be between 0 and 5.", issue.Message);
            },
            issue =>
            {
                Assert.Equal("maximum_cover_amount", issue.Field);
                Assert.Equal(
                    "Above the usual maximum of 8,500,000 — non-standard, confirm before pricing.",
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

        var hardCapProduct = CreateProduct(softCoverCap: false);
        var hardCapCategory = new LsdbCategory(
            LsdbVariants.Standalone,
            "Multiple",
            "No",
            "Own or Similar")
        {
            BenefitMultiple = 2m,
            MaximumCoverAmount = 9000000m,
            Nra = 65,
            DefinitionOfDisability = "Own or Similar",
            ReductionPeriod = "Income Tapering"
        };
        var hardCapIssue = Assert.Single(
            hardCapProduct.ValidateFields(hardCapCategory, 0));
        Assert.Equal(
            "Maximum cover amount must not exceed 8,500,000.",
            hardCapIssue.Message);
        Assert.Equal(ValidationSeverity.Error, hardCapIssue.Severity);
    }

    [Fact]
    public void NumericChoiceFieldsAreNotCheckedAndInstallmentDefaultRemainsInteger()
    {
        var product = CreateProduct();
        var category = Assert.IsType<LsdbCategory>(
            product.NewFor(LsdbVariants.Standalone));
        category.Nra = 65;
        category.WaitingPeriod = 999;
        category.IncludeInstallments = true;

        var issue = Assert.Single(product.ValidateFields(category, 0));

        Assert.Equal("lsdb_installment_period", issue.Field);
        Assert.Equal("Must be one of: 20, 40, 60.", issue.Message);
        Assert.Equal(ProductFieldValueKind.Integer, category.LsdbInstallmentPeriod?.Kind);
    }

    private static Lsdb CreateProduct(bool softCoverCap = true)
    {
        var referenceData = new ReferenceData(softCoverCap);
        return new Lsdb(
            new CategoryMasterData(referenceData),
            new FieldDefaults(referenceData));
    }

    private sealed class ReferenceData(bool softCoverCap) :
        ICategoryReferenceData,
        IFieldDefaults
    {
        public IReadOnlyList<CategoryFieldReference> GetFields() =>
        [
            Field("cover_type", "Cover type", "Benefit structure", "text", defaultValue: "Multiple"),
            Field("benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float"),
            Field("maximum_cover_amount", "Maximum cover amount", "Cover amounts", "num", "float"),
            Field("cover_net_of_tax", "Cover net of tax", "Benefit structure", "bool"),
            Field("include_orb", "Include ORB", "Benefit structure", "text", defaultValue: "No"),
            Field("nra", "NRA", "NRA", "num", "int", "65"),
            Field("deferred_retirals", "Deferred retirals", "NRA", "bool"),
            Field("deferred_retirement_age", "Deferred retirement age", "NRA", "num", "int"),
            Field("include_conversion_option", "Include conversion option", "Additional selections", "bool"),
            Field("definition_of_disability", "Definition of disability", "Additional selections", "text", defaultValue: "Own or Similar"),
            Field("waiting_period", "Waiting period (months)", "Additional selections", "num", "int", "6"),
            Field("reduction_period", "Reduction period", "Additional selections", "text", defaultValue: "Income Tapering"),
            Field("include_installments", "Include installments", "Additional selections", "bool"),
            Field("lsdb_installment_period", "Installment period", "Additional selections", "text", defaultValue: "40"),
            Field("allow_backdating", "Allow backdating", "Additional selections", "bool")
        ];

        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];

        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() =>
        [
            new("COVER_TYPES_STD", "Multiple", 0),
            new("COVER_TYPES_STD", "Age Bands", 1),
            new("COVER_TYPES_STD", "Cover in member data", 2),
            new("INCLUDE_ORB", "No", 0),
            new("INCLUDE_ORB", "ORB", 1),
            new("NRA_CHOICES", "55", 0),
            new("NRA_CHOICES", "60", 1),
            new("NRA_CHOICES", "65", 2),
            new("NRA_CHOICES", "Custom", 3),
            new("DEFERRED_NRA_CHOICES", "70", 0),
            new("DEFERRED_NRA_CHOICES", "75", 1),
            new("DEFERRED_NRA_CHOICES", "99", 2),
            new("DISABILITY_DEFS", "Own or Similar", 0),
            new("DISABILITY_DEFS", "Own occupation", 1),
            new("WAITING_PERIODS_LSDB", "3", 0),
            new("WAITING_PERIODS_LSDB", "6", 1),
            new("WAITING_PERIODS_LSDB", "12", 2),
            new("REDUCTION_PERIODS", "Income Tapering", 0),
            new("REDUCTION_PERIODS", "40%", 1),
            new("LSDB_INSTALLMENT_PERIODS", "20", 0),
            new("LSDB_INSTALLMENT_PERIODS", "40", 1),
            new("LSDB_INSTALLMENT_PERIODS", "60", 2)
        ];

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() =>
        [
            new("BENEFIT_MULTIPLE_MAX", "LSDB", "5", null),
            new(
                "MAX_COVER_CAP",
                "LSDB",
                "8500000",
                softCoverCap ? "true" : "false")
        ];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];

        public IReadOnlyList<FieldDefaultRecord> GetDefaults() =>
        [
            new("LSDB", "benefit_multiple", "accelerator", "3", "num"),
            new("LSDB", "benefit_multiple", "standalone", "2", "num"),
            new("LSDB", "maximum_cover_amount", "accelerator", "8500000", "num"),
            new("LSDB", "maximum_cover_amount", "standalone", "8500000", "num"),
            new("LSDB", "deferred_retirement_age", "accelerator", "75", "num"),
            new("LSDB", "deferred_retirement_age", "standalone", "70", "num")
        ];

        private static CategoryFieldReference Field(
            string key,
            string label,
            string section,
            string kind,
            string? numType = null,
            string? defaultValue = null) =>
            new()
            {
                ProductCode = "LSDB",
                ProductLabel = "LSDB",
                FieldKey = key,
                Label = label,
                Section = section,
                Kind = kind,
                NumType = numType,
                Default = defaultValue
            };
    }
}
