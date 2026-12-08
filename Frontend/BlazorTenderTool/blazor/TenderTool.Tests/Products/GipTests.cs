#nullable enable

using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Products;

public sealed class GipTests
{
    [Fact]
    public void ProductMetadataUsesReferenceOptionsAndDefaults()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<GipCategory>(product.New());
        var populated = Assert.IsType<GipCategory>(product.NewFor());

        Assert.Equal("GIP", product.Code);
        Assert.Equal("Group Income Protection", product.Name);
        Assert.Equal("Flat", blank.CoverType);
        Assert.Null(blank.Nra);
        Assert.Equal("", blank.TaxOptions);
        Assert.False(blank.IncludeConversionOption);
        Assert.Equal(65, populated.Nra);
        Assert.Equal("Taxed", populated.TaxOptions);
        Assert.Equal("Fixed", populated.EscalationType);
        Assert.Equal("5%", populated.EscalationPct);
        Assert.Equal("1 month", populated.WaitingPeriod);
        Assert.Equal("No", populated.Backdating);
        Assert.Equal("No", populated.PreExBefore);
        Assert.Equal("Yes", populated.PreExAfter);
        Assert.Equal(
            [
                "cover_type",
                "nra",
                "tax_options",
                "escalation_type",
                "escalation_pct",
                "waiting_period",
                "backdating",
                "include_conversion_option",
                "pre_ex_before",
                "pre_ex_after"
            ],
            product.Fields.Select(field => field.Key));
        Assert.Equal(
            ["55", "60", "65", "Custom NRA"],
            product.Fields.Single(field => field.Key == "nra").Choices);
        Assert.Equal(
            ["Taxed", "Untaxed"],
            product.Fields.Single(field => field.Key == "tax_options").Choices);
        Assert.True(product.Fields.Single(field => field.Key == "nra").Editable);
        Assert.Equal("Benefit structure", product.Fields[0].Section);
        Assert.Equal("Cover type", product.Fields[0].Label);
        Assert.False(product.Fields.Single(field => field.Key == "cover_type").HasDefault);
    }

    [Fact]
    public void NestedTileConversionPreservesPythonTruthinessAndStringification()
    {
        var product = CreateProduct();
        var converted = product.FromTile(new GipTile
        {
            HasCategoryName = true,
            CategoryName = ProductFieldValue.FromBoolean(false),
            Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["cover_type"] = ProductFieldValue.FromInteger(0),
                ["nra"] = ProductFieldValue.FromNumber(63.5m),
                ["tax_options"] = ProductFieldValue.FromBoolean(false),
                ["escalation_type"] = ProductFieldValue.FromBoolean(true),
                ["escalation_pct"] = ProductFieldValue.FromInteger(0),
                ["waiting_period"] = ProductFieldValue.FromText(" 1 month "),
                ["backdating"] = ProductFieldValue.FromText(null),
                ["include_conversion_option"] = ProductFieldValue.FromText("yes"),
                ["pre_ex_before"] = ProductFieldValue.FromInteger(0),
                ["pre_ex_after"] = ProductFieldValue.FromInteger(1)
            }
        });

        Assert.Equal("False", converted.CategoryName);
        Assert.Equal("Flat", converted.CoverType);
        Assert.Equal(63.5m, converted.Nra);
        Assert.Equal("", converted.TaxOptions);
        Assert.Equal("True", converted.EscalationType);
        Assert.Equal("", converted.EscalationPct);
        Assert.Equal(" 1 month ", converted.WaitingPeriod);
        Assert.Equal("", converted.Backdating);
        Assert.True(converted.IncludeConversionOption);
        Assert.Equal("", converted.PreExBefore);
        Assert.Equal("1", converted.PreExAfter);

        var defaults = product.FromTile(new GipTile());
        Assert.Equal("", defaults.CategoryName);
        Assert.Equal("Flat", defaults.CoverType);
        Assert.Null(defaults.Nra);
        Assert.False(defaults.IncludeConversionOption);
    }

    [Fact]
    public void FlatTileConversionDistinguishesMissingAndExplicitNullName()
    {
        var product = CreateProduct();
        var missing = Assert.IsType<GipCategory>(
            product.FromTile(new Dictionary<string, ProductFieldValue?>()));
        var explicitNull = Assert.IsType<GipCategory>(product.FromTile(
            new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["category_name"] = null
            }));

        Assert.Equal("", missing.CategoryName);
        Assert.Equal("None", explicitNull.CategoryName);
        Assert.Equal("Flat", missing.CoverType);
        Assert.Equal("Flat", explicitNull.CoverType);
    }

    [Fact]
    public void ValidationRequiresOnlyPricingChoicesAndUsesGipTipNraOptions()
    {
        var product = CreateProduct();
        var invalid = new GipCategory("Flat")
        {
            Nra = 54,
            TaxOptions = "Invalid",
            EscalationType = "Invalid but optional",
            EscalationPct = "",
            WaitingPeriod = "Invalid",
            Backdating = "",
            PreExBefore = "Invalid but optional",
            PreExAfter = "Invalid but optional"
        };

        var issues = product.ValidateFields(invalid, 3);

        Assert.Collection(
            issues,
            issue =>
            {
                Assert.Equal("nra", issue.Field);
                Assert.Equal("NRA must be one of: 55, 60, 65, Custom NRA.", issue.Message);
                Assert.Equal(3, issue.Index);
            },
            issue =>
            {
                Assert.Equal("tax_options", issue.Field);
                Assert.Equal("Must be one of: Taxed, Untaxed.", issue.Message);
            },
            issue =>
            {
                Assert.Equal("escalation_pct", issue.Field);
                Assert.Equal("Must be one of: 0%, 5%.", issue.Message);
            },
            issue =>
            {
                Assert.Equal("waiting_period", issue.Field);
                Assert.Equal("Must be one of: 1 month, 3 months.", issue.Message);
            },
            issue =>
            {
                Assert.Equal("backdating", issue.Field);
                Assert.Equal("Must be one of: No, 3 months.", issue.Message);
            });

        invalid.Nra = 62.5m;
        invalid.NraText = null;
        invalid.TaxOptions = "Taxed";
        invalid.EscalationPct = "5%";
        invalid.WaitingPeriod = "1 month";
        invalid.Backdating = "No";
        Assert.Empty(product.ValidateFields(invalid, 3));
    }

    [Fact]
    public void MissingCoverTypeDefaultFailsExplicitly()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => CreateProduct(coverTypeDefault: null));

        Assert.Equal(
            "Category master data must provide a valid GIP cover-type default.",
            error.Message);
    }

    private static Gip CreateProduct(string? coverTypeDefault = "Flat")
    {
        var referenceData = new ReferenceData(coverTypeDefault);
        return new Gip(
            new CategoryMasterData(referenceData),
            new FieldDefaults(referenceData));
    }

    private sealed class ReferenceData(string? coverTypeDefault) :
        ICategoryReferenceData,
        IFieldDefaults
    {
        private static readonly (string Key, string Label, string Section, string Kind, string? NumType)[] Fields =
        [
            ("cover_type", "Cover type", "Benefit structure", "text", null),
            ("nra", "NRA", "NRA", "num", "int"),
            ("tax_options", "Tax options", "Options", "text", null),
            ("escalation_type", "Escalation type", "Options", "text", null),
            ("escalation_pct", "Escalation %", "Options", "text", null),
            ("waiting_period", "Waiting period", "Options", "text", null),
            ("backdating", "Backdating", "Options", "text", null),
            ("include_conversion_option", "Include conversion option", "Options", "bool", null),
            ("pre_ex_before", "Pre-existing (before)", "Options", "text", null),
            ("pre_ex_after", "Pre-existing (after)", "Options", "text", null)
        ];

        public IReadOnlyList<CategoryFieldReference> GetFields() =>
            Fields.Select(field => new CategoryFieldReference
            {
                ProductCode = "GIP",
                ProductLabel = "Group Income Protection",
                FieldKey = field.Key,
                Label = field.Label,
                Section = field.Section,
                Kind = field.Kind,
                NumType = field.NumType,
                Default = field.Key == "cover_type" ? coverTypeDefault : null
            }).ToList();

        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];

        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() =>
        [
            new("COVER_TYPES_GIPTIP", "Flat", 0),
            new("COVER_TYPES_GIPTIP", "Salary-linked", 1),
            new("NRA_CHOICES_GIPTIP", "55", 0),
            new("NRA_CHOICES_GIPTIP", "60", 1),
            new("NRA_CHOICES_GIPTIP", "65", 2),
            new("NRA_CHOICES_GIPTIP", "Custom NRA", 3),
            new("TAX_OPTIONS", "Taxed", 0),
            new("TAX_OPTIONS", "Untaxed", 1),
            new("ESCALATION_TYPES_GIPTIP", "None", 0),
            new("ESCALATION_TYPES_GIPTIP", "Fixed", 1),
            new("ESCALATION_PCTS", "0%", 0),
            new("ESCALATION_PCTS", "5%", 1),
            new("WAITING_PERIODS_GIPTIP", "1 month", 0),
            new("WAITING_PERIODS_GIPTIP", "3 months", 1),
            new("BACKDATING", "No", 0),
            new("BACKDATING", "3 months", 1),
            new("PRE_EX", "No", 0),
            new("PRE_EX", "Yes", 1)
        ];

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() => [];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];

        public IReadOnlyList<FieldDefaultRecord> GetDefaults() =>
        [
            new("GIP", "nra", null, "65", "num"),
            new("GIP", "tax_options", null, "Taxed", "text"),
            new("GIP", "escalation_type", null, "Fixed", "text"),
            new("GIP", "escalation_pct", null, "5%", "text"),
            new("GIP", "waiting_period", null, "1 month", "text"),
            new("GIP", "backdating", null, "No", "text"),
            new("GIP", "pre_ex_before", null, "No", "text"),
            new("GIP", "pre_ex_after", null, "Yes", "text")
        ];
    }
}
