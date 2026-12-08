#nullable enable

using System.Globalization;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Products;

public sealed class FcTests
{
    [Fact]
    public void ProductMetadataUsesReferenceDataAndNewForAppliesDefaults()
    {
        var product = CreateProduct();
        var blank = Assert.IsType<FcCategory>(product.New());
        var populated = Assert.IsType<FcCategory>(product.NewFor());

        Assert.Equal("FC", product.Code);
        Assert.Equal("Family Cover", product.Name);
        Assert.Equal("", blank.CategoryName);
        Assert.False(blank.PensionerCategory);
        Assert.False(blank.DeferredRetirals);
        Assert.Null(blank.Nra);
        Assert.Null(blank.DeferredRetirementAge);
        Assert.Null(blank.PrimaryInsuredPerson);
        Assert.Equal(65, populated.Nra);
        Assert.Equal(70, populated.DeferredRetirementAge);
        Assert.Equal(2, populated.MaximumNoOfSpouses);
        Assert.Equal("Member & Spouse", populated.FamilyUnit);
        Assert.Equal(20000m, populated.PrimaryInsuredPerson);
        Assert.Equal(0m, populated.ParentsCover);

        Assert.Equal(
            [
                "pensioner_category",
                "deferred_retirals",
                "deferred_retirement_age",
                "nra",
                "maximum_no_of_spouses",
                "include_cover_to_continue",
                "paid_up_benefits",
                "death_paid_up_benefits",
                "lsdb_paid_up_benefits",
                "death_and_lsdb_paid_up_benefits",
                "family_unit",
                "primary_insured_person",
                "insured_spouse",
                "child_14_plus",
                "child_6_13",
                "child_2_5",
                "child_under_2",
                "child_stillborn",
                "parents_cover"
            ],
            product.Fields.Select(field => field.Key));
        Assert.Equal(
            ["Member", "Member, Spouse & Child", "Member & Spouse", "Member & Child"],
            product.Fields.Single(field => field.Key == "family_unit").Choices);
        Assert.Equal(
            ["60", "65", "Custom"],
            product.Fields.Single(field => field.Key == "nra").Choices);
        Assert.Equal(
            ["1", "2"],
            product.Fields.Single(field => field.Key == "maximum_no_of_spouses").Choices);
        Assert.Equal("NRA", product.Fields[2].Section);
        Assert.Equal("Deferred retirement age", product.Fields[2].Label);
        Assert.True(product.Fields[3].Editable);
    }

    [Fact]
    public void FamilyUnitGatesOnlySupportedSpouseAndChildOptions()
    {
        var product = CreateProduct();
        var spouseField = product.Fields.Single(field => field.Key == "insured_spouse");
        var childField = product.Fields.Single(field => field.Key == "child_14_plus");

        Assert.False(spouseField.IsEnabled(new FcCategory { FamilyUnit = "Member" }));
        Assert.False(childField.IsEnabled(new FcCategory { FamilyUnit = "Member" }));
        Assert.True(spouseField.IsEnabled(
            new FcCategory { FamilyUnit = "Member & Spouse" }));
        Assert.False(childField.IsEnabled(
            new FcCategory { FamilyUnit = "Member & Spouse" }));
        Assert.False(spouseField.IsEnabled(
            new FcCategory { FamilyUnit = "Member & Child" }));
        Assert.True(childField.IsEnabled(
            new FcCategory { FamilyUnit = "Member & Child" }));
        Assert.True(spouseField.IsEnabled(
            new FcCategory { FamilyUnit = "Member, Spouse & Child" }));
        Assert.True(childField.IsEnabled(
            new FcCategory { FamilyUnit = "Member, Spouse & Child" }));
        Assert.False(spouseField.IsEnabled(
            new FcCategory { FamilyUnit = "Unsupported spouse option" }));
    }

    [Fact]
    public void NestedTileConversionPreservesPythonDefaultsAndCoercion()
    {
        var product = CreateProduct();
        var converted = product.FromTile(new FcTile
        {
            HasCategoryName = true,
            CategoryName = ProductFieldValue.FromBoolean(false),
            Fields = new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["pensioner_category"] = ProductFieldValue.FromText("Yes"),
                ["deferred_retirals"] = ProductFieldValue.FromInteger(0),
                ["deferred_retirement_age"] = ProductFieldValue.FromNumber(63.5m),
                ["nra"] = ProductFieldValue.FromText("65"),
                ["maximum_no_of_spouses"] = ProductFieldValue.FromText("R2"),
                ["family_unit"] = ProductFieldValue.FromInteger(0),
                ["primary_insured_person"] = ProductFieldValue.FromText("R 1,000.50"),
                ["parents_cover"] = ProductFieldValue.FromText("0")
            }
        });

        Assert.Equal("False", converted.CategoryName);
        Assert.True(converted.PensionerCategory);
        Assert.False(converted.DeferredRetirals);
        Assert.Equal(64, converted.DeferredRetirementAge);
        Assert.Equal(65, converted.Nra);
        Assert.Equal(2, converted.MaximumNoOfSpouses);
        Assert.Equal("", converted.FamilyUnit);
        Assert.Equal(1000.5m, converted.PrimaryInsuredPerson);
        Assert.Equal(0m, converted.ParentsCover);
        Assert.Null(converted.InsuredSpouse);

        var missing = product.FromTile(new FcTile());
        Assert.Equal("", missing.CategoryName);
        Assert.Null(missing.Nra);
        Assert.False(missing.PensionerCategory);
        Assert.Equal("", missing.FamilyUnit);
    }

    [Fact]
    public void FlatTileConversionPreservesExplicitNullCategoryName()
    {
        var product = CreateProduct();
        var category = Assert.IsType<FcCategory>(product.FromTile(
            new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal)
            {
                ["category_name"] = null
            }));

        Assert.Equal("None", category.CategoryName);
    }

    [Fact]
    public void InactiveDependentsAreRetainedButNotValidated()
    {
        var product = CreateProduct();
        var category = new FcCategory
        {
            Nra = 65,
            FamilyUnit = "Member, Spouse & Child",
            InsuredSpouse = -1m,
            Child14Plus = -2m
        };

        category.FamilyUnit = "Member & Spouse";
        Assert.Equal(-2m, category.Child14Plus);
        Assert.Contains(product.ValidateFields(category, 0), issue => issue.Field == "insured_spouse");
        Assert.DoesNotContain(product.ValidateFields(category, 0), issue => issue.Field == "child_14_plus");

        category.FamilyUnit = "Member & Child";
        Assert.Equal(-1m, category.InsuredSpouse);
        Assert.DoesNotContain(product.ValidateFields(category, 0), issue => issue.Field == "insured_spouse");
        Assert.Contains(product.ValidateFields(category, 0), issue => issue.Field == "child_14_plus");
    }

    [Fact]
    public void ValidationUsesReferenceBoundsAndInclusiveParentsFloor()
    {
        var product = CreateProduct();
        var category = new FcCategory
        {
            Nra = 65,
            FamilyUnit = "Member, Spouse & Child",
            PrimaryInsuredPerson = 5000m,
            InsuredSpouse = 0m,
            Child6To13 = 50001m,
            ParentsCover = 0m
        };

        var issues = product.ValidateFields(category, 4);

        Assert.Collection(
            issues,
            issue =>
            {
                Assert.Equal("primary_insured_person", issue.Field);
                Assert.Equal("Primary insured person must be greater than 5,000.", issue.Message);
                Assert.Equal(4, issue.Index);
            },
            issue =>
            {
                Assert.Equal("insured_spouse", issue.Field);
                Assert.Equal("Insured spouse must be greater than 0.", issue.Message);
            },
            issue =>
            {
                Assert.Equal("child_6_13", issue.Field);
                Assert.Equal("Child 6-13 must not exceed 50,000.", issue.Message);
            });

        category.PrimaryInsuredPerson = 5001m;
        category.InsuredSpouse = 1m;
        category.Child6To13 = 50000m;
        category.ParentsCover = 12001m;
        var parentIssue = Assert.Single(product.ValidateFields(category, 4));
        Assert.Equal("parents_cover", parentIssue.Field);
        Assert.Equal("Parents cover must not exceed 12,000.", parentIssue.Message);

        category.ParentsCover = 0m;
        Assert.Empty(product.ValidateFields(category, 4));
    }

    [Fact]
    public void ValidationChecksNraDeferredAgeAndReferenceBackedSelections()
    {
        var product = CreateProduct();
        var invalid = new FcCategory
        {
            Nra = 58,
            DeferredRetirals = true,
            DeferredRetirementAge = 57,
            MaximumNoOfSpouses = 3,
            FamilyUnit = "Unsupported"
        };

        var issues = product.ValidateFields(invalid, 2);

        Assert.Collection(
            issues,
            issue =>
            {
                Assert.Equal("nra", issue.Field);
                Assert.Equal("NRA must be one of: 60, 65, Custom.", issue.Message);
            },
            issue =>
            {
                Assert.Equal("deferred_retirement_age", issue.Field);
                Assert.Equal("Must be >= NRA.", issue.Message);
            },
            issue =>
            {
                Assert.Equal("maximum_no_of_spouses", issue.Field);
                Assert.Equal(
                    "Maximum no. of spouses must be one of: 1, 2.",
                    issue.Message);
            },
            issue =>
            {
                Assert.Equal("family_unit", issue.Field);
                Assert.Equal(
                    "Family unit must be one of: Member, Member, Spouse & Child, Member & Spouse, Member & Child.",
                    issue.Message);
            });

        invalid.NraText = "Custom";
        invalid.DeferredRetirals = false;
        invalid.MaximumNoOfSpouses = null;
        invalid.FamilyUnit = "";
        Assert.Empty(product.ValidateFields(invalid, 2));
    }

    [Fact]
    public void MissingReferenceBoundsFailExplicitly()
    {
        var product = CreateProduct(includeBounds: false);

        var error = Assert.Throws<InvalidOperationException>(
            () => product.ValidateFields(new FcCategory { Nra = 65 }, 0));

        Assert.Contains("valid minimum for FC field 'primary_insured_person'", error.Message);
    }

    private static Fc CreateProduct(bool includeBounds = true)
    {
        var referenceData = new ReferenceData(includeBounds);
        return new Fc(
            new CategoryMasterData(referenceData),
            new FieldDefaults(referenceData));
    }

    private sealed class ReferenceData(bool includeBounds) :
        ICategoryReferenceData,
        IFieldDefaults
    {
        private static readonly (string Key, string Label, string Section, string Kind, string? NumType)[] Fields =
        [
            ("pensioner_category", "Pensioner category", "Structure", "bool", null),
            ("deferred_retirals", "Deferred retirals", "NRA", "bool", null),
            ("deferred_retirement_age", "Deferred retirement age", "NRA", "num", "int"),
            ("nra", "NRA", "NRA", "num", "int"),
            ("maximum_no_of_spouses", "Maximum no. of spouses", "Structure", "num", "int"),
            ("include_cover_to_continue", "Include cover to continue", "Structure", "bool", null),
            ("paid_up_benefits", "Paid-up benefits", "Paid-up", "bool", null),
            ("death_paid_up_benefits", "Death paid-up benefits", "Paid-up", "bool", null),
            ("lsdb_paid_up_benefits", "LSDB paid-up benefits", "Paid-up", "bool", null),
            ("death_and_lsdb_paid_up_benefits", "Death & LSDB paid-up benefits", "Paid-up", "bool", null),
            ("family_unit", "Family unit", "Structure", "text", null),
            ("primary_insured_person", "Primary insured person", "Cover amounts", "num", "float"),
            ("insured_spouse", "Insured spouse", "Cover amounts", "num", "float"),
            ("child_14_plus", "Child 14+", "Cover amounts", "num", "float"),
            ("child_6_13", "Child 6–13", "Cover amounts", "num", "float"),
            ("child_2_5", "Child 2–5", "Cover amounts", "num", "float"),
            ("child_under_2", "Child under 2", "Cover amounts", "num", "float"),
            ("child_stillborn", "Stillborn child", "Cover amounts", "num", "float"),
            ("parents_cover", "Parents cover", "Cover amounts", "num", "float")
        ];

        private static readonly IReadOnlyDictionary<string, (string Min, string Max)> Bounds =
            new Dictionary<string, (string, string)>(StringComparer.Ordinal)
            {
                ["primary_insured_person"] = ("5000", "100000"),
                ["insured_spouse"] = ("0", "100000"),
                ["child_14_plus"] = ("0", "100000"),
                ["child_6_13"] = ("0", "50000"),
                ["child_2_5"] = ("0", "20000"),
                ["child_under_2"] = ("0", "20000"),
                ["child_stillborn"] = ("0", "20000"),
                ["parents_cover"] = ("0", "12000")
            };

        private static readonly string[] FamilyUnits =
        [
            "Member",
            "Member, Spouse & Child",
            "Member & Spouse",
            "Member & Child"
        ];

        public IReadOnlyList<CategoryFieldReference> GetFields() =>
            Fields.Select((field, index) =>
            {
                Bounds.TryGetValue(field.Key, out var bounds);
                return new CategoryFieldReference
                {
                    ProductCode = "FC",
                    ProductLabel = "Family Cover",
                    FieldKey = field.Key,
                    Label = field.Label,
                    Section = field.Section,
                    Kind = field.Kind,
                    NumType = field.NumType,
                    Min = includeBounds && bounds != default ? bounds.Min : null,
                    Max = includeBounds && bounds != default ? bounds.Max : null,
                    Editable = field.Key == "nra" ? "TRUE" : null,
                    Notes = index.ToString(CultureInfo.InvariantCulture)
                };
            }).ToList();

        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];

        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() =>
        [
            .. FamilyUnits.Select((value, index) =>
                new CategoryDropdownOption("FAMILY_UNITS", value, index)),
            new("DEFERRED_NRA_CHOICES", "65", 0),
            new("DEFERRED_NRA_CHOICES", "70", 1),
            new("NRA_CHOICES", "60", 0),
            new("NRA_CHOICES", "65", 1),
            new("NRA_CHOICES", "Custom", 2),
            new("FC_MAX_SPOUSES", "1", 0),
            new("FC_MAX_SPOUSES", "2", 1)
        ];

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() => [];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];

        public IReadOnlyList<FieldDefaultRecord> GetDefaults() =>
        [
            new("FC", "deferred_retirement_age", null, "70", "num"),
            new("FC", "maximum_no_of_spouses", null, "2", "num"),
            new("FC", "family_unit", null, "Member & Spouse", "text"),
            new("FC", "primary_insured_person", null, "20000", "num"),
            new("FC", "insured_spouse", null, "10000", "num"),
            new("FC", "parents_cover", null, "0", "num")
        ];
    }
}
