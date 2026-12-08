#nullable enable

using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;
using OrbProductDetail = TenderTool.Domain.Orb.OrbProductDetail;

namespace TenderTool.Tests.Rules;

public sealed class QuoteValidationInputContractTests
{
    [Fact]
    public void QuoteRepresentsGoldenValidationInputsWithoutDuplicatingSharedCategories()
    {
        var products = CreateRegistry();
        var state = new AppState(products);
        var category = state.AddCategory("Category A")!;
        var quote = state.ActiveQuote;
        quote.SetScheme(new Scheme
        {
            Details = new SchemeDetails
            {
                SchemeName = "Synthetic Scheme",
                CommencementDate = new DateOnly(2026, 1, 1),
                CalculationDate = new DateOnly(2026, 1, 1),
                Broker = "Synthetic Broker",
                Doer = "Synthetic Doer",
                Checker = "Synthetic Checker",
                QuoteNumber = 1
            },
            Rating = new RatingSelections
            {
                RatingRegion = "South Africa",
                PrimaryIndustry = "Synthetic Industry"
            }
        });

        quote.SetAllocated("GLA", category.Id, true);
        quote.SetVariant("LSDB", LsdbVariants.Accelerator);
        quote.SetAllocated("LSDB", category.Id, true);
        quote.SetAllocated("FC", category.Id, true);
        quote.SetAllocated("GIP", category.Id, true);
        var gla = new GlaCategory
        {
            CategoryName = category.Name,
            IncludeOrb = "ORB",
            Nra = 65,
            ConversionOptionStructure = "Invalid synthetic choice",
            CtcDefinition = "Invalid synthetic choice"
        };
        quote.SetBenefit("GLA", category.Id, gla);
        var lsdb = new LsdbCategory(
            LsdbVariants.Accelerator,
            "",
            "",
            "")
        {
            CategoryName = category.Name,
            ReductionPeriod = "Invalid synthetic choice"
        };
        quote.SetBenefit("LSDB", category.Id, lsdb);
        quote.SetBenefit(
            "FC",
            category.Id,
            new FcCategory { CategoryName = category.Name });
        quote.SetBenefit(
            "GIP",
            category.Id,
            new GipCategory
            {
                CategoryName = category.Name,
                TaxOptions = "Invalid synthetic choice",
                Backdating = "Invalid synthetic choice"
            });

        var orb = new OrbProductDetail
        {
            BenefitStructure = "Invalid synthetic choice",
            AgeBands = [new() { StartAge = 18.5m }]
        };
        var orbValue = Assert.IsAssignableFrom<IBenefitValue>(orb);
        quote.Benefits.SetBenefitDetail("GLA", category.Id, orbValue);
        var orbIssue = Assert.Single(ProductRules.CheckOrbFields(
            "GLA",
            quote.Benefits.GetBenefitDetail("GLA", category.Id),
            category.Id.Value,
            gla,
            new OrbMasterData(new OrbReferenceData())));
        quote.Benefits.SetBenefitDetail("GIP", category.Id, new GipTipBenefit());
        quote.Benefits.SetBenefitDetail("Extended Family Cover", category.Id, new ExtFcBenefit());
        quote.Members.SetSheetRows(
            MemberData.MasterSheet,
            [
                new MemberRow
                {
                    Name = "Synthetic Member",
                    MemberId = "SYN001",
                    Gender = "M",
                    Dob = "01/01/1980",
                    Salary = 50000,
                    Status = "A",
                    DateOfDisability = "",
                    GlaCat = category.Id.Value,
                    FcCat = category.Id.Value,
                    GipCat = category.Id.Value,
                    TipCat = category.Id.Value,
                    MaritalStatus = "Single"
                }
            ]);
        quote.Members.SetSheetRows(
            "Member Data - GLA",
            [new MemberRow { Name = "Synthetic Member", CategoryFlag = category.Id.Value, Nra = 65 }]);
        quote.PremiumRefund.Enabled = true;
        quote.PremiumRefund.Period = 3;
        quote.PremiumRefund.PremiumDefinition = "Gross Premium";
        quote.PremiumRefund.SharePct = 0.5m;
        quote.PremiumRefund.PctOfPremium = 0.85m;
        quote.PremiumRefund.LossesCarriedForward = "Yes";
        quote.PremiumRefund.ProLoading = 0.03m;
        quote.PremiumRefund.Applies["GLA"] = true;

        Assert.Same(category, state.Categories.Get(category.Id));
        Assert.Equal("Synthetic Scheme", quote.Scheme.Details.SchemeName);
        Assert.Equal(new DateOnly(2026, 1, 1), quote.Scheme.Details.CalculationDate);
        Assert.Equal("South Africa", quote.Scheme.Rating.RatingRegion);
        Assert.Equal("Synthetic Industry", quote.Scheme.Rating.PrimaryIndustry);
        Assert.True(quote.IsAllocated("GLA", category.Id));
        Assert.Same(gla, quote.Benefit("GLA", category.Id));
        Assert.Equal(
            "Invalid synthetic choice",
            gla.ConversionOptionStructure);
        Assert.Equal("Invalid synthetic choice", gla.CtcDefinition);
        Assert.Equal(
            "Invalid synthetic choice",
            Assert.IsType<LsdbCategory>(quote.Benefit("LSDB", category.Id)).ReductionPeriod);
        Assert.Null(Assert.IsType<FcCategory>(quote.Benefit("FC", category.Id)).Nra);
        Assert.Equal(
            "Invalid synthetic choice",
            Assert.IsType<GipCategory>(quote.Benefit("GIP", category.Id)).TaxOptions);
        Assert.Equal(LsdbVariants.Accelerator, quote.VariantOf("LSDB"));
        Assert.Contains("LSDB", quote.Selection!.SelectedCodes());
        Assert.Contains("GIP", quote.Selection.SelectedCodes());
        Assert.Same(orb, quote.Benefits.GetBenefitDetail("GLA", category.Id));
        Assert.Equal("benefit_structure", orbIssue.Field);
        var copiedOrb = Assert.IsType<OrbProductDetail>(
            quote.Benefits.Copy().GetBenefitDetail("GLA", category.Id));
        Assert.NotSame(orb.AgeBands, copiedOrb.AgeBands);
        Assert.NotSame(orb.AgeBands[0], copiedOrb.AgeBands[0]);
        Assert.Equal(18.5m, copiedOrb.AgeBands[0].StartAge);
        Assert.IsType<GipTipBenefit>(quote.Benefits.GetBenefitDetail("GIP", category.Id));
        Assert.IsType<ExtFcBenefit>(
            quote.Benefits.GetBenefitDetail("Extended Family Cover", category.Id));
        Assert.Equal(
            "Synthetic Member",
            Assert.Single(quote.Members.GetSheetRows(MemberData.MasterSheet)).Name);
        Assert.Equal(
            category.Id.Value,
            Assert.Single(quote.Members.GetSheetRows("Member Data - GLA")).CategoryFlag);
        Assert.True(quote.PremiumRefund.Enabled);
        Assert.True(quote.PremiumRefund.AppliesTo("GLA"));
        Assert.IsType<OrbProductDetail>(BenefitDetailFactory.NewDetail("GLA"));
    }

    [Fact]
    public void QuoteImplementsProductAvailabilityContractUsingAllocationAndSelectedVariant()
    {
        var quote = new Quote("Quote 1", products: CreateRegistry());
        var categoryId = new CategoryId(CategoryId.FirstCode);

        quote.SetVariant("LSDB", LsdbVariants.Accelerator);
        quote.SetAllocated("LSDB", categoryId, true);
        quote.SetAllocated("Terminal Illness Cover", categoryId, true);

        var availability = Assert.IsAssignableFrom<IProductAvailabilityState>(quote);
        var issues = ProductAvailability.ValidateProductDependencies(availability);

        Assert.Contains(
            issues,
            issue => issue.Area == "LSDB"
                && issue.Field == "variant"
                && issue.Message == "LSDB Accelerator requires GLA.");
        Assert.Contains(
            issues,
            issue => issue.Area == "Terminal Illness Cover"
                && issue.Message == "Terminal Illness Cover requires GLA.");
        Assert.Equal(LsdbVariants.Accelerator, quote.VariantOf("LSDB"));
        Assert.Contains("LSDB", quote.Selection!.SelectedCodes());
        Assert.Contains("Terminal Illness Cover", quote.Selection.SelectedCodes());
    }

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

        return new ProductRegistry(productCodes.Select(code => new ContractProduct(code)));
    }

    private sealed class ContractProduct(string code) : Product
    {
        private static readonly IReadOnlyList<Variant> LsdbOptions =
        [
            new(LsdbVariants.Standalone, "Standalone"),
            new(LsdbVariants.Accelerator, "Accelerator")
        ];

        public override string Code => code;

        public override IReadOnlyList<Variant> Variants =>
            code == "LSDB" ? LsdbOptions : Array.Empty<Variant>();

        public override IProductCategoryData New() =>
            new ProductRuleCategory { HasVariantField = code == "LSDB" };
    }

    private sealed class OrbReferenceData : IOrbMasterReferenceData
    {
        public IReadOnlyList<OrbFieldInfo> GetFields() =>
        [
            new("benefit_structure", "dropdown", "STRUCTURES", "", "", "")
        ];

        public IReadOnlyList<OrbOptionGroup> GetOptionGroups() =>
        [
            new("STRUCTURES", ["Allowed synthetic choice"])
        ];
    }
}
