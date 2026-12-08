#nullable enable

using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;
using TenderTool.Domain.Validation;

namespace TenderTool.Tests.Rules;

public sealed class ValidationTests
{
    [Fact]
    public void EmptyQuotePreservesSchemeAndCategorySectionOrder()
    {
        var quote = CreateQuote(scheme: new Scheme());
        var issues = Validation.ValidateQuote(
            quote,
            new CategorySet(),
            CreateCategoryMasterData(),
            CreateOrbMasterData(),
            includeMembers: false);

        Assert.Equal(
            [
                ("scheme_name", "Scheme name is required."),
                ("commencement", "Commencement date is required."),
                ("broker", "Broker name is required."),
                ("country", "Country is required."),
                ("doer", "Doer is required."),
                ("checker", "Checker is required."),
                ("industry", "Industry (primary) is required."),
                ("", "Add at least one category.")
            ],
            issues.Select(issue => (issue.Field, issue.Message)));
        Assert.Equal(ValidationSeverity.Warning, issues[^1].Severity);
        Assert.All(issues.Take(7), issue => Assert.Equal("inputs", issue.Area));
        Assert.All(issues, issue => Assert.Equal(-1, issue.Index));
        Assert.Equal("categories", issues[^1].Area);
    }

    [Fact]
    public void CategoryValidationUsesCategoryCodesAndPythonNameRules()
    {
        var categories = new CategorySet();
        var padded = categories.Add(" A ")!;
        var duplicate = categories.Add("a")!;
        var blank = categories.Add("   ")!;

        var issues = Validation.ValidateCategories(categories);

        Assert.Equal(
            [
                ("name", padded.Id.Value, "Remove leading/trailing spaces."),
                ("name", duplicate.Id.Value, "Duplicate category name."),
                ("name", blank.Id.Value, "Category name is required.")
            ],
            issues.Select(issue => (issue.Field, issue.Index, issue.Message)));
        Assert.All(issues, issue => Assert.Equal(ValidationSeverity.Error, issue.Severity));
    }

    [Fact]
    public void ProductValidationWarnsForNoCategoriesAndDelegatesFieldChecks()
    {
        var product = new TestProduct("GLA");
        var missing = Assert.Single(Validation.ValidateProducts(
            product,
            Array.Empty<IProductCategoryData?>()));
        Assert.Equal("Add at least one GLA category.", missing.Message);
        Assert.Equal(ValidationSeverity.Warning, missing.Severity);

        var padded = new ProductRuleCategory();
        padded.SetFieldValue("category_name", ProductFieldValue.FromText(" Alpha "));
        padded.SetFieldValue("test_invalid", ProductFieldValue.FromText("bad"));
        var duplicate = new ProductRuleCategory();
        duplicate.SetFieldValue("category_name", ProductFieldValue.FromText("alpha"));

        var issues = Validation.ValidateProducts(product, [padded, duplicate]);

        Assert.Equal(
            [
                ("category_name", 0, "Remove leading/trailing spaces."),
                ("test_invalid", 0, "Synthetic product field is invalid."),
                ("category_name", 1, "Duplicate category name.")
            ],
            issues.Select(issue => (issue.Field, issue.Index, issue.Message)));
    }

    [Fact]
    public void QuoteValidationSortsAllocatedCategoriesAndReportsRemovedCategories()
    {
        var categories = new CategorySet();
        var first = categories.Add("First")!;
        var second = categories.Add("Second")!;
        var quote = CreateQuote();
        quote.SetAllocated("GLA", second.Id, true);
        quote.SetAllocated("GLA", first.Id, true);
        quote.SetBenefit("GLA", first.Id, InvalidProductCategory("first"));
        quote.SetBenefit("GLA", second.Id, InvalidProductCategory("second"));

        var issues = Validation.ValidateQuote(
            quote,
            categories,
            CreateCategoryMasterData(),
            CreateOrbMasterData(),
            includeMembers: false);

        Assert.Equal(
            new[] { first.Id.Value, second.Id.Value },
            issues.Select(issue => issue.Index));

        categories.Remove(first.Id);
        issues = Validation.ValidateQuote(
            quote,
            categories,
            CreateCategoryMasterData(),
            CreateOrbMasterData(),
            includeMembers: false);

        Assert.Equal(
            ("GLA", first.Id.Value, "Allocated to a category that no longer exists."),
            (issues[0].Area, issues[0].Index, issues[0].Message));
        Assert.Equal("test_invalid", issues[1].Field);
        Assert.Equal(second.Id.Value, issues[1].Index);
    }

    [Fact]
    public void SelectedProductWithoutAllocationWarnsAndMemberChecksAreOptional()
    {
        var quote = CreateQuote();
        quote.Selection!.TurnOn("GLA");
        quote.Members.SetSheetRows(
            MemberData.MasterSheet,
            [InvalidMember()]);

        var issues = Validation.ValidateQuote(
            quote,
            new CategorySet(),
            CreateCategoryMasterData(),
            CreateOrbMasterData(),
            includeMembers: false);

        Assert.Equal(
            [
                ("categories", "Add at least one category."),
                ("GLA", "GLA is selected but covers no category.")
            ],
            issues.Select(issue => (issue.Area, issue.Message)));
        Assert.Equal(ValidationSeverity.Warning, issues[1].Severity);
    }

    [Fact]
    public void ProductDependencyIssuesPrecedeAllocatedProductFieldIssues()
    {
        var categories = new CategorySet();
        var category = categories.Add("Synthetic")!;
        var quote = CreateQuote();
        quote.SetVariant("LSDB", "accelerator");
        quote.SetAllocated("LSDB", category.Id, true);
        quote.SetBenefit("LSDB", category.Id, InvalidProductCategory("field"));

        var issues = Validation.ValidateQuote(
            quote,
            categories,
            CreateCategoryMasterData(),
            CreateOrbMasterData(),
            includeMembers: false);

        Assert.Equal(
            [
                ("LSDB", "variant", -1, "LSDB Accelerator requires GLA."),
                ("LSDB", "test_invalid", category.Id.Value,
                    "Synthetic product field is invalid.")
            ],
            issues.Select(issue =>
                (issue.Area, issue.Field, issue.Index, issue.Message)));
        Assert.Equal(ValidationSeverity.Error, issues[0].Severity);
    }

    [Fact]
    public void RichDetailsCustomNraProAndMembersFollowPythonSectionOrder()
    {
        var categories = new CategorySet();
        var category = categories.Add("Synthetic")!;
        var quote = CreateQuote();
        quote.SetAllocated("GLA", category.Id, true);
        quote.SetBenefit(
            "GLA",
            category.Id,
            new GlaCategory { CategoryName = category.Name, IncludeOrb = "ORB", NraText = "Custom" });
        quote.Benefits.SetBenefitDetail(
            "GLA",
            category.Id,
            new OrbProductDetail
            {
                BenefitStructure = "Invalid",
                AgeBands =
                [
                    new() { StartAge = 18 },
                    new() { StartAge = 18 }
                ]
            });
        quote.Members.SetSheetRows(
            "Member Data - GLA",
            [new MemberRow { Name = "Synthetic NRA", CategoryFlag = category.Id.Value }]);
        quote.Members.SetSheetRows(MemberData.MasterSheet, [InvalidMember()]);
        quote.PremiumRefund.Enabled = true;
        quote.PremiumRefund.Period = 4;

        var issues = Validation.ValidateQuote(
            quote,
            categories,
            CreateCategoryMasterData(),
            CreateOrbMasterData(),
            includeMembers: false);

        Assert.Equal(
            ["benefit_structure", "age_bands.1.start_age", "nra", "period"],
            issues.Select(issue => issue.Field));
        Assert.Equal("members", issues[2].Area);
        Assert.Equal(
            "GLA category 1000 has Custom NRA selected - this member's own NRA is required.",
            issues[2].Message);

        var fullIssues = Validation.ValidateQuote(
            quote,
            categories,
            CreateCategoryMasterData(),
            CreateOrbMasterData(),
            includeMembers: true);

        Assert.Equal(
            "period",
            fullIssues[^2].Field);
        Assert.Equal("gender", fullIssues[^1].Field);
        Assert.Equal("members", fullIssues[^1].Area);
        Assert.Equal("Gender must be M or F", fullIssues[^1].Message);
    }

    [Fact]
    public void IntegratedValidationUsesTypedQuoteStateAcrossMajorSections()
    {
        var categories = new CategorySet();
        var category = categories.Add("Integrated")!;
        var quote = CreateQuote();
        quote.SetScheme(ValidScheme());
        quote.SetAllocated("GLA", category.Id, true);
        quote.SetAllocated("GIP", category.Id, true);

        var gla = InvalidProductCategory("product");
        gla.SetFieldValue("category_name", ProductFieldValue.FromText(category.Name));
        gla.SetFieldValue("nra", ProductFieldValue.FromText("Custom"));
        quote.SetBenefit("GLA", category.Id, gla);
        quote.Benefits.SetBenefitDetail(
            "GIP",
            category.Id,
            new GipTipBenefit
            {
                Initial = new PeriodDef { DisabilityType = "Invalid" }
            });
        quote.Members.SetSheetRows(
            "Member Data - GLA",
            [new MemberRow { Name = "Synthetic NRA", CategoryFlag = category.Id.Value }]);
        quote.Members.SetSheetRows(MemberData.MasterSheet, [InvalidMember()]);
        quote.PremiumRefund.Enabled = true;
        quote.PremiumRefund.Period = 4;

        var issues = Validation.ValidateQuote(
            quote,
            categories,
            CreateCategoryMasterData(),
            CreateOrbMasterData(),
            includeMembers: true);

        Assert.Equal(
            [
                ("GLA", "test_invalid", "Synthetic product field is invalid."),
                ("GIP", "initial.disability_type",
                    $"Must be one of: {string.Join(", ", new BenefitDetailOptions(CreateCategoryMasterData()).DisabilityTypes)}."),
                ("members", "nra",
                    "GLA category 1000 has Custom NRA selected - this member's own NRA is required."),
                ("PRO", "period", "Must be one of: 3, 12."),
                ("members", "gender", "Gender must be M or F")
            ],
            issues.Select(issue => (issue.Area, issue.Field, issue.Message)));
        Assert.All(issues, issue => Assert.Equal(ValidationSeverity.Error, issue.Severity));
    }

    private static Quote CreateQuote(Scheme? scheme = null) =>
        new(
            "Synthetic quote",
            scheme ?? ValidScheme(),
            products: CreateRegistry());

    private static Scheme ValidScheme() => new()
    {
        Details = new SchemeDetails
        {
            SchemeName = "Synthetic scheme",
            CommencementDate = new DateOnly(2026, 1, 1),
            CalculationDate = new DateOnly(2026, 1, 1),
            Broker = "Synthetic broker",
            Doer = "Synthetic doer",
            Checker = "Synthetic checker",
            QuoteNumber = 1
        },
        Rating = new RatingSelections
        {
            RatingRegion = "South Africa",
            PrimaryIndustry = "Synthetic industry"
        }
    };

    private static ProductRuleCategory InvalidProductCategory(string value)
    {
        var category = new ProductRuleCategory();
        category.SetFieldValue("test_invalid", ProductFieldValue.FromText(value));
        return category;
    }

    private static MemberRow InvalidMember() =>
        new()
        {
            Name = "Synthetic invalid member",
            MemberId = "SYN001",
            Gender = "X",
            Dob = "1980-01-01",
            Salary = 50000,
            Status = "A"
        };

    private static ProductRegistry CreateRegistry()
    {
        string[] productCodes =
        [
            "GLA",
            "LSDB",
            "CI",
            "Spouse - GLA",
            "Spouse - LSDB",
            "FC",
            "GIP",
            "TIP",
            "Terminal Illness Cover",
            "Accidental Death",
            "Accidental Disability",
            "Dismemberment",
            "Spouses & Children's Income Cover",
            "Education",
            "Extended Family Cover"
        ];

        return new ProductRegistry(productCodes.Select(code => new TestProduct(code)));
    }

    private static CategoryMasterData CreateCategoryMasterData() =>
        new(new TestCategoryReferenceData());

    private static OrbMasterData CreateOrbMasterData() =>
        new(new TestOrbReferenceData());

    private sealed class TestProduct(string code) : Product
    {
        private static readonly IReadOnlyList<Variant> LsdbVariants =
        [
            new("standalone", "Standalone"),
            new("accelerator", "Accelerator")
        ];

        public override string Code => code;

        public override IReadOnlyList<Variant> Variants =>
            code == "LSDB" ? LsdbVariants : Array.Empty<Variant>();

        public override IProductCategoryData New() =>
            new ProductRuleCategory { HasVariantField = code == "LSDB" };

        public override List<ValidationIssue> ValidateFields(
            IProductCategoryData? category,
            int index)
        {
            if (category is not IProductRuleCategory ruleCategory
                || !ruleCategory.TryGetFieldValue("test_invalid", out var value)
                || value is null)
            {
                return [];
            }

            return
            [
                new ValidationIssue(
                    Code,
                    "test_invalid",
                    index,
                    "Synthetic product field is invalid.")
            ];
        }
    }

    private sealed class TestCategoryReferenceData : ICategoryReferenceData
    {
        public IReadOnlyList<CategoryFieldReference> GetFields() => [];

        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];

        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() =>
        [
            new("PRO_PERIOD", "3", 0),
            new("PRO_PERIOD", "12", 1),
            new("PRO_PREMIUM_DEFINITION", "Gross Premium", 0),
            new("PRO_PREMIUM_DEFINITION", "Gross Premium Less CO and Cost of PRO", 1),
            new("PRO_SHARE_PCT", "50", 0),
            new("PRO_PCT_OF_PREMIUM", "85", 0),
            .. ChoiceReferenceFixture.Options.Where(option => option.OptionGroup != "YES_NO"),
            new("YES_NO", "Yes", 0),
            new("YES_NO", "No", 1)
        ];

        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() => [];

        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];
    }

    private sealed class TestOrbReferenceData : IOrbMasterReferenceData
    {
        public IReadOnlyList<OrbFieldInfo> GetFields() =>
        [
            new("benefit_structure", "dropdown", "STRUCTURES", "", "", "")
        ];

        public IReadOnlyList<OrbOptionGroup> GetOptionGroups() =>
        [
            new("STRUCTURES", ["Allowed"])
        ];
    }
}
