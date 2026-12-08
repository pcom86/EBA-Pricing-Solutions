#nullable enable

using System.Text.Json;
using TenderTool.Domain.Rules;

namespace TenderTool.Tests.Rules;

public sealed class CategoryMasterDataTests
{
    [Fact]
    public void FieldsForFiltersVariantsPreservesOrderAndReturnsFreshLists()
    {
        var data = new FakeCategoryReferenceData();
        data.Fields.AddRange(
        [
            Field("SYN", "shared", null),
            Field("SYN", "base", ""),
            Field("SYN", "standalone", "standalone"),
            Field("SYN", "accelerator", "accelerator"),
            Field("OTHER", "other", null)
        ]);
        var masterData = new CategoryMasterData(data);

        var selected = masterData.FieldsFor("SYN", "standalone");
        Assert.Equal(
            ["shared", "base", "standalone"],
            selected.Select(field => field.FieldKey));
        selected.Clear();
        Assert.Equal(
            ["shared", "base", "standalone"],
            masterData.FieldsFor("SYN", "standalone")
                .Select(field => field.FieldKey));
        Assert.Equal(
            ["shared", "base", "standalone", "accelerator"],
            masterData.FieldsFor("SYN").Select(field => field.FieldKey));
        Assert.Empty(masterData.FieldsFor("syn"));
    }

    [Fact]
    public void DetailFieldsForUsesExactGroupAndPreservesSourceOrder()
    {
        var data = new FakeCategoryReferenceData();
        data.DetailFields.AddRange(
        [
            new() { ProductGroup = "synthetic", FieldKey = "first" },
            new() { ProductGroup = "other", FieldKey = "other" },
            new() { ProductGroup = "synthetic", FieldKey = "second" }
        ]);
        var masterData = new CategoryMasterData(data);

        var fields = masterData.DetailFieldsFor("synthetic");

        Assert.Equal(["first", "second"], fields.Select(field => field.FieldKey));
        fields.Clear();
        Assert.Equal(
            2,
            masterData.DetailFieldsFor("synthetic").Count);
        Assert.Empty(masterData.DetailFieldsFor("Synthetic"));
    }

    [Fact]
    public void OptionsSortsByOrderReturnsFreshListAndThrowsForUnknownGroup()
    {
        var data = new FakeCategoryReferenceData();
        data.DropdownOptions.AddRange(
        [
            new("synthetic", "third", 3),
            new("synthetic", "first", 1),
            new("synthetic", "second", 2)
        ]);
        var masterData = new CategoryMasterData(data);

        var values = masterData.Options("synthetic");
        Assert.Equal(["first", "second", "third"], values);
        values[0] = "changed";
        Assert.Equal(
            ["first", "second", "third"],
            masterData.Options("synthetic"));

        var error = Assert.Throws<KeyNotFoundException>(
            () => masterData.Options("missing"));
        Assert.Equal(
            "Unknown dropdown option_group: 'missing'. "
            + "Check DropdownOptions sheet in tender_tool_category_master.xlsx.",
            error.Message);
    }

    [Fact]
    public void AllowsConversionUsesImportedOptionMetadata()
    {
        var data = new FakeCategoryReferenceData();
        data.DropdownOptions.AddRange(
        [
            new("CI_PRODUCT_OPTIONS", "Cancer_Protect", 0, false),
            new("CI_PRODUCT_OPTIONS", "Core", 1, true)
        ]);
        var masterData = new CategoryMasterData(data);

        Assert.False(masterData.AllowsConversion("Cancer_Protect"));
        Assert.True(masterData.AllowsConversion("Core"));
        Assert.True(masterData.AllowsConversion("Unrecognized"));
    }

    [Fact]
    public void DropdownOptionJsonRoundTripPreservesConversionMetadata()
    {
        CategoryDropdownOption[] options =
        [
            new("CI_PRODUCT_OPTIONS", "Cancer_Protect", 0, false),
            new("CI_PRODUCT_OPTIONS", "Core", 1, true)
        ];

        var roundTrip = JsonSerializer.Deserialize<CategoryDropdownOption[]>(
            JsonSerializer.Serialize(options));

        Assert.Equal(options, roundTrip);
    }

    [Fact]
    public void KeyedCapsUseFirstExactMatchAndPreserveSoftParsing()
    {
        var data = new FakeCategoryReferenceData();
        data.KeyedCaps.AddRange(
        [
            new("CI_MAX_COVER", "Synthetic", "1234.5", null),
            new("CI_MAX_COVER", "Synthetic", "9999", null),
            new("CI_MAX_COVER", null, "777", null),
            new("BENEFIT_MULTIPLE_MAX", "SYN", "7.5", null),
            new("BENEFIT_MULTIPLE_MAX", "SYN_UNDERSCORE", "1_0", null),
            new("BENEFIT_MULTIPLE_MAX", "SYN_BAD", "bad", null),
            new("BENEFIT_MULTIPLE_MAX", "SYN_NULL", null, null),
            new("MAX_COVER_CAP", "SYN", "5000", " true "),
            new("MAX_COVER_CAP", "OTHER", "300", "yes")
        ]);
        var masterData = new CategoryMasterData(data);

        Assert.Equal(1234.5, masterData.CiMaxCover("Synthetic"));
        Assert.Null(masterData.CiMaxCover("synthetic"));
        Assert.Null(masterData.CiMaxCover(null));
        Assert.Equal(7.5, masterData.BenefitMultipleMax("SYN"));
        Assert.Equal(10, masterData.BenefitMultipleMax("SYN_UNDERSCORE"));
        Assert.Throws<ArgumentException>(
            () => masterData.BenefitMultipleMax("SYN_BAD"));
        Assert.Throws<ArgumentNullException>(
            () => masterData.BenefitMultipleMax("SYN_NULL"));
        Assert.Null(masterData.BenefitMultipleMax("missing"));
        Assert.Equal(
            new MaxCoverCap(5000, true),
            masterData.MaxCoverCap("SYN"));
        Assert.Equal(
            new MaxCoverCap(300, false),
            masterData.MaxCoverCap("OTHER"));
        Assert.Null(masterData.MaxCoverCap("missing"));
    }

    [Fact]
    public void NraLookupsUseOptionsAndPythonNumericFallback()
    {
        var data = new FakeCategoryReferenceData();
        data.DropdownOptions.AddRange(
        [
            new("NRA_CHOICES", "65", 1),
            new("NRA_CHOICES", "Custom", 2),
            new("NRA_CHOICES", "60", 0),
            new("NRA_CHOICES_GIPTIP", "Custom NRA", 2),
            new("NRA_CHOICES_GIPTIP", "60", 1),
            new("NRA_CHOICES_GIPTIP", "55", 0)
        ]);
        var masterData = new CategoryMasterData(data);

        Assert.Equal(["60", "65", "Custom"], masterData.NraChoices());
        Assert.Equal(
            ["55", "60", "Custom NRA"],
            masterData.NraChoices(giptip: true));
        Assert.True(masterData.IsValidNra(" 60 "));
        Assert.True(masterData.IsValidNra(60));
        Assert.True(masterData.IsValidNra(60.9));
        Assert.False(masterData.IsValidNra("60.9"));
        Assert.False(masterData.IsValidNra("custom"));
        Assert.True(masterData.IsValidNra(" Custom NRA ", giptip: true));
        Assert.True(masterData.NraIsCustom(" CUSTOM "));
        Assert.True(masterData.NraIsCustom("custom nra"));
        Assert.False(masterData.NraIsCustom("customized"));
        Assert.False(masterData.NraIsCustom(null));
        Assert.Throws<ArgumentException>(
            () => masterData.IsValidNra(double.NaN));
        Assert.Throws<OverflowException>(
            () => masterData.IsValidNra(double.PositiveInfinity));
    }

    [Fact]
    public void ProOptionsMapOnlySupportedFieldsAndPreserveErrorMessage()
    {
        var data = new FakeCategoryReferenceData();
        data.DropdownOptions.AddRange(
        [
            new("PRO_PERIOD", "2", 1),
            new("PRO_PERIOD", "1", 0),
            new("PRO_PREMIUM_DEFINITION", "synthetic premium", 0),
            new("PRO_SHARE_PCT", "synthetic share", 0),
            new("PRO_PCT_OF_PREMIUM", "synthetic percentage", 0)
        ]);
        var masterData = new CategoryMasterData(data);

        Assert.Equal(["1", "2"], masterData.ProOptions("period"));
        Assert.Equal(
            ["synthetic premium"],
            masterData.ProOptions("premium_definition"));
        Assert.Equal(
            ["synthetic share"],
            masterData.ProOptions("share_pct"));
        Assert.Equal(
            ["synthetic percentage"],
            masterData.ProOptions("pct_of_premium"));
        var error = Assert.Throws<KeyNotFoundException>(
            () => masterData.ProOptions("pro_loading"));
        Assert.Equal(
            "pro_options() has no discrete list for 'pro_loading' — "
            + "see pyside6/rules/category_master_data.py's PRO_TABLES section / "
            + "OpenItems #11.",
            error.Message);
    }

    [Fact]
    public void CrossFieldRulesUseCaseInsensitiveRegexAndSkipNullValues()
    {
        var data = new FakeCategoryReferenceData();
        data.CrossFieldRules.AddRange(
        [
            new() { AppliesTo = "synthetic product", Field = "first" },
            new() { AppliesTo = null, Field = "null" },
            new() { AppliesTo = "SYNTHETIC category", Field = "second" },
            new() { AppliesTo = "other", Field = "other" }
        ]);
        var masterData = new CategoryMasterData(data);

        Assert.Equal(
            ["first", "second"],
            masterData.CrossFieldRulesFor("synthetic").Select(rule => rule.Field));
        Assert.Equal(
            ["second"],
            masterData.CrossFieldRulesFor("^synthetic category$")
                .Select(rule => rule.Field));
    }

    private static CategoryFieldReference Field(
        string productCode,
        string fieldKey,
        string? variant) =>
        new()
        {
            ProductCode = productCode,
            ProductLabel = "Synthetic product",
            FieldKey = fieldKey,
            Label = fieldKey,
            Section = "Synthetic",
            Kind = "text",
            Variant = variant
        };

    private sealed class FakeCategoryReferenceData : ICategoryReferenceData
    {
        public List<CategoryFieldReference> Fields { get; } = [];
        public List<CategoryDetailFieldReference> DetailFields { get; } = [];
        public List<CategoryDropdownOption> DropdownOptions { get; } = [];
        public List<CategoryKeyedCap> KeyedCaps { get; } = [];
        public List<CategoryCrossFieldRule> CrossFieldRules { get; } = [];

        public IReadOnlyList<CategoryFieldReference> GetFields() => Fields;

        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() =>
            DetailFields;

        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() =>
            DropdownOptions;

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() => KeyedCaps;

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() =>
            CrossFieldRules;
    }
}
