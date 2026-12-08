#nullable enable

using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Products;

public sealed class GlaTests
{
    [Fact]
    public void ProductMetadataUsesReferenceChoicesAndSourceDefaults()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<GlaCategory>(product.New());
        var populated = Assert.IsType<GlaCategory>(product.NewFor());

        Assert.Equal("GLA", product.Code);
        Assert.Equal("Group Life Assurance", product.Name);
        Assert.Equal("Multiple", blank.CoverType);
        Assert.Equal("No", blank.IncludeOrb);
        Assert.Null(blank.BenefitMultiple);
        Assert.Null(blank.Nra);
        Assert.Equal(3m, populated.BenefitMultiple);
        Assert.Equal(65, populated.Nra);
        Assert.Equal(70, populated.DeferredRetirementAge);
        Assert.Equal("Retirement and Withdrawal", populated.ConversionOptionStructure);
        Assert.Equal("Other disability", populated.CtcDefinition);
        Assert.Equal(
            [
                "pensioner_category",
                "cover_type",
                "benefit_multiple",
                "cover_net_of_tax",
                "include_orb",
                "nra",
                "deferred_retirals",
                "deferred_retirement_age",
                "include_conversion_option",
                "conversion_option_structure",
                "include_cover_to_continue",
                "ctc_definition"
            ],
            product.Fields.Select(field => field.Key));
        Assert.Equal(
            ["Multiple", "Age Bands", "Cover in member data"],
            product.Fields.Single(field => field.Key == "cover_type").Choices);
        Assert.Equal(
            ["No", "ORB"],
            product.Fields.Single(field => field.Key == "include_orb").Choices);
        Assert.Equal("Benefit structure", product.Fields[1].Section);
        Assert.Equal("Cover type", product.Fields[1].Label);
        Assert.True(product.Fields.Single(field => field.Key == "nra").Editable);
    }

    [Fact]
    public void ConditionalFieldsFollowSourceFlags()
    {
        var product = CreateProduct();
        var multiple = product.Fields.Single(field => field.Key == "benefit_multiple");
        var deferredAge = product.Fields.Single(
            field => field.Key == "deferred_retirement_age");
        var conversion = product.Fields.Single(
            field => field.Key == "conversion_option_structure");
        var ctc = product.Fields.Single(field => field.Key == "ctc_definition");

        Assert.True(multiple.IsEnabled(new GlaCategory("Multiple", "No")));
        Assert.False(multiple.IsEnabled(new GlaCategory("Age Bands", "No")));
        Assert.False(deferredAge.IsEnabled(new GlaCategory("Multiple", "No")));
        Assert.True(deferredAge.IsEnabled(new GlaCategory("Multiple", "No")
        {
            DeferredRetirals = true
        }));
        Assert.False(conversion.IsEnabled(new GlaCategory("Multiple", "No")));
        Assert.False(ctc.IsEnabled(new GlaCategory("Multiple", "No")));
        Assert.True(conversion.IsEnabled(new GlaCategory("Multiple", "No")
        {
            IncludeConversionOption = true
        }));
        Assert.True(ctc.IsEnabled(new GlaCategory("Multiple", "No")
        {
            IncludeConversionOption = true
        }));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void CtcChoiceValidationFollowsConversionNotCtcFlag(bool conversion, bool ctc)
    {
        var product = CreateProduct();
        var category = new GlaCategory("Multiple", "No")
        {
            IncludeConversionOption = conversion,
            IncludeCoverToContinue = ctc,
            CtcDefinition = ""
        };
        var field = product.Fields.Single(item => item.Key == "ctc_definition");
        Assert.Equal(conversion, field.IsEnabled(category));
        Assert.Equal(conversion, product.ValidateFields(category, 1000).Any(issue => issue.Field == "ctc_definition"));
        category.CtcDefinition = "Other disability";
        category.IncludeConversionOption = false;
        Assert.Equal("Other disability", category.CtcDefinition);
        Assert.DoesNotContain(product.ValidateFields(category, 1000), issue => issue.Field == "ctc_definition");
    }

    [Fact]
    public void NestedTileConversionUsesPythonFalseyFallbacksAndCoercion()
    {
        var product = CreateProduct();
        var converted = product.FromTile(new GlaTile
        {
            HasCategoryName = true,
            CategoryName = ProductFieldValue.FromBoolean(false),
            Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["pensioner_category"] = ProductFieldValue.FromText("yes"),
                ["cover_type"] = ProductFieldValue.FromInteger(0),
                ["benefit_multiple"] = ProductFieldValue.FromText("3.5"),
                ["cover_net_of_tax"] = ProductFieldValue.FromInteger(1),
                ["include_orb"] = ProductFieldValue.FromText(null),
                ["nra"] = ProductFieldValue.FromNumber(64.5m),
                ["deferred_retirals"] = ProductFieldValue.FromText("false"),
                ["deferred_retirement_age"] = ProductFieldValue.FromText("70.5"),
                ["include_conversion_option"] = ProductFieldValue.FromText("Y"),
                ["conversion_option_structure"] = ProductFieldValue.FromInteger(0),
                ["include_waiver"] = ProductFieldValue.FromInteger(0),
                ["include_cover_to_continue"] = ProductFieldValue.FromBoolean(true),
                ["ctc_definition"] = ProductFieldValue.FromText("Other disability")
            }
        });

        Assert.Equal("False", converted.CategoryName);
        Assert.Equal("Multiple", converted.CoverType);
        Assert.Equal(3.5m, converted.BenefitMultiple);
        Assert.True(converted.PensionerCategory);
        Assert.True(converted.CoverNetOfTax);
        Assert.Equal("No", converted.IncludeOrb);
        Assert.Equal(64.5m, converted.Nra);
        Assert.False(converted.DeferredRetirals);
        Assert.Equal(70, converted.DeferredRetirementAge);
        Assert.True(converted.IncludeConversionOption);
        Assert.Equal("", converted.ConversionOptionStructure);
        Assert.False(converted.HasField("include_waiver"));
        Assert.False(converted.TryGetFieldValue("include_waiver", out _));
        Assert.True(converted.IncludeCoverToContinue);
        Assert.Equal("Other disability", converted.CtcDefinition);

        var missing = product.FromTile(new GlaTile());
        Assert.Equal("", missing.CategoryName);
        Assert.Equal("Multiple", missing.CoverType);
        Assert.Equal("No", missing.IncludeOrb);
        Assert.Null(missing.Nra);
    }

    [Fact]
    public void FlatTileConversionPreservesExplicitNullCategoryName()
    {
        var product = CreateProduct();
        var category = Assert.IsType<GlaCategory>(product.FromTile(
            new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["category_name"] = null
            }));

        Assert.Equal("None", category.CategoryName);
    }

    [Fact]
    public void ValidationUsesSourceChoiceGatesAndSharedRulesInOrder()
    {
        var product = CreateProduct();
        var category = new GlaCategory("Multiple", "No")
        {
            CoverType = "Multiple",
            BenefitMultiple = 6m,
            IncludeOrb = "Invalid",
            Nra = 54,
            DeferredRetirals = true,
            DeferredRetirementAge = 53,
            IncludeConversionOption = true,
            ConversionOptionStructure = "Invalid",
            CtcDefinition = "Invalid"
        };

        var issues = product.ValidateFields(category, 2);

        Assert.Collection(
            issues,
            issue =>
            {
                Assert.Equal("include_orb", issue.Field);
                Assert.Equal("Must be one of: No, ORB.", issue.Message);
            },
            issue =>
            {
                Assert.Equal("conversion_option_structure", issue.Field);
                Assert.Equal(
                    "Must be one of: Retirement and Withdrawal, Withdrawal Only.",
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
                Assert.Equal("benefit_multiple", issue.Field);
                Assert.Equal("Must be between 0 and 5.", issue.Message);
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
    }

    [Fact]
    public void ChoiceFieldsAreNotValidatedWhenDisabledAndCtcIsNotRequiredByCtcFlag()
    {
        var product = CreateProduct();
        var category = new GlaCategory("Multiple", "No")
        {
            Nra = 65,
            BenefitMultiple = 3m,
            IncludeOrb = "No",
            IncludeConversionOption = false,
            ConversionOptionStructure = "Invalid",
            CtcDefinition = "",
            IncludeCoverToContinue = true
        };

        Assert.Empty(product.ValidateFields(category, 0));
    }

    private static Gla CreateProduct() =>
        new(new CategoryMasterData(new ReferenceData()));

    private sealed class ReferenceData : ICategoryReferenceData
    {
        private static readonly (string Key, string Label, string Section, string Kind, string? NumType, string? Default)[] Fields =
        [
            ("pensioner_category", "Pensioner category", "Benefit structure", "bool", null, null),
            ("cover_type", "Cover type", "Benefit structure", "text", null, "Multiple"),
            ("benefit_multiple", "Benefit multiple", "Benefit structure", "num", "float", "3"),
            ("cover_net_of_tax", "Cover net of tax", "Benefit structure", "bool", null, null),
            ("include_orb", "Include ORB", "Benefit structure", "text", null, "No"),
            ("nra", "NRA", "NRA", "num", "int", "65"),
            ("deferred_retirals", "Deferred retirals", "NRA", "bool", null, null),
            ("deferred_retirement_age", "Deferred retirement age", "NRA", "num", "int", "70"),
            ("include_conversion_option", "Include conversion option", "Additional selections", "bool", null, null),
            ("conversion_option_structure", "Conversion option structure", "Additional selections", "text", null, "Retirement and Withdrawal"),
            ("include_waiver", "Include waiver", "Additional selections", "bool", null, null),
            ("include_cover_to_continue", "Include cover to continue", "Additional selections", "bool", null, null),
            ("ctc_definition", "CTC definition", "Additional selections", "text", null, "Other disability")
        ];

        public IReadOnlyList<CategoryFieldReference> GetFields() =>
            Fields.Select(field => new CategoryFieldReference
            {
                ProductCode = "GLA",
                ProductLabel = "Group Life Assurance",
                FieldKey = field.Key,
                Label = field.Label,
                Section = field.Section,
                Kind = field.Kind,
                NumType = field.NumType,
                Default = field.Default
            }).ToList();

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
            new("DEFERRED_NRA_CHOICES", "65", 0),
            new("DEFERRED_NRA_CHOICES", "70", 1),
            new("CONVERSION_STRUCTURES", "Retirement and Withdrawal", 0),
            new("CONVERSION_STRUCTURES", "Withdrawal Only", 1),
            new("CTC_DEFS", "Other disability", 0),
            new("CTC_DEFS", "Own occupation", 1)
        ];

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() =>
        [
            new("BENEFIT_MULTIPLE_MAX", "GLA", "5", null)
        ];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];
    }
}
