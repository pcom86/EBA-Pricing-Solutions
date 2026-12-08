#nullable enable

using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Tests.Rules;

namespace TenderTool.Tests.Products;

public sealed class RulesTests
{
    [Fact]
    public void CheckBenefitMultipleHandlesInactiveRequiredAndBounds()
    {
        var category = new ProductRuleCategory();
        category.SetFieldValue("cover", ProductFieldValue.FromText("Single"));
        Assert.Empty(
            ProductRules.CheckBenefitMultiple(
                "SYN",
                category,
                2,
                coverTypeAttribute: "cover"));

        category.SetFieldValue("cover", ProductFieldValue.FromText("Multiple"));
        var missing = Assert.Single(
            ProductRules.CheckBenefitMultiple(
                "SYN",
                category,
                2,
                coverTypeAttribute: "cover"));
        Assert.Equal("Required when cover type is Multiple.", missing.Message);

        category.SetFieldValue("benefit_multiple", ProductFieldValue.FromNumber(10m));
        Assert.Empty(ProductRules.CheckBenefitMultiple("SYN", category, 2));
        category.SetFieldValue("benefit_multiple", ProductFieldValue.FromNumber(0m));
        var outside = Assert.Single(ProductRules.CheckBenefitMultiple("SYN", category, 2));
        Assert.Equal("Must be between 0 and 10.", outside.Message);
        category.SetFieldValue("benefit_multiple", ProductFieldValue.FromNumber(2.5m));
        Assert.Empty(
            ProductRules.CheckBenefitMultiple(
                "SYN",
                category,
                2,
                maximum: 2.5m));
        var tinyBound = Assert.Single(
            ProductRules.CheckBenefitMultiple(
                "SYN",
                category,
                2,
                maximum: 0.0000001m));
        Assert.Equal("Must be between 0 and 1e-07.", tinyBound.Message);
    }

    [Fact]
    public void CheckAmountPreservesRequiredFloorMaximumAndSoftWarningSemantics()
    {
        var category = new ProductRuleCategory();
        Assert.Equal(
            "Cover is required.",
            Assert.Single(
                ProductRules.CheckAmount("SYN", category, 4, "amount", "Cover", required: true))
                .Message);

        category.SetFieldValue("amount", ProductFieldValue.FromNumber(0m));
        Assert.Equal(
            "Cover must be greater than 0.",
            Assert.Single(
                ProductRules.CheckAmount("SYN", category, 4, "amount", "Cover"))
                .Message);
        Assert.Equal(
            "Cover must be greater than 2.",
            Assert.Single(
                ProductRules.CheckAmount(
                    "SYN",
                    category,
                    4,
                    "amount",
                    "Cover",
                    minimum: 2.5m))
                .Message);
        Assert.Empty(
            ProductRules.CheckAmount(
                "SYN",
                category,
                4,
                "amount",
                "Cover",
                floorInclusive: true));

        category.SetFieldValue("amount", ProductFieldValue.FromNumber(101000m));
        var warning = Assert.Single(
            ProductRules.CheckAmount(
                "SYN",
                category,
                4,
                "amount",
                "Cover",
                maximum: 100000m,
                soft: true));
        Assert.Equal(
            "Above the usual maximum of 100,000 — non-standard, confirm before pricing.",
            warning.Message);
        Assert.Equal("warn", warning.Severity);

        var error = Assert.Single(
            ProductRules.CheckAmount(
                "SYN",
                category,
                4,
                "amount",
                "Cover",
                maximum: 100000m));
        Assert.Equal("Cover must not exceed 100,000.", error.Message);
    }

    [Fact]
    public void CheckNraUsesInjectedOptionsAndRecognizesCustomValues()
    {
        var masterData = new CategoryMasterData(new FakeReferenceData());
        var category = new ProductRuleCategory();
        Assert.Equal(
            "NRA is required.",
            Assert.Single(ProductRules.CheckNra("GIP", category, 0, masterData)).Message);

        category.SetFieldValue("nra", ProductFieldValue.FromText(" Custom NRA "));
        Assert.Empty(
            ProductRules.CheckNra(
                "GIP",
                category,
                0,
                masterData,
                gipTip: true));

        category.SetFieldValue("nra", ProductFieldValue.FromText("60"));
        Assert.Empty(ProductRules.CheckNra("GIP", category, 0, masterData));
        category.SetFieldValue("nra", ProductFieldValue.FromText("55"));
        Assert.Empty(
            ProductRules.CheckNra(
                "GIP",
                category,
                0,
                masterData,
                gipTip: true));
        Assert.Equal(
            "NRA must be one of: 60, 65, Custom.",
            Assert.Single(
                ProductRules.CheckNra(
                    "GIP",
                    category,
                    0,
                    masterData))
                .Message);
    }

    [Fact]
    public void CheckDeferredSkipsDisabledHandlesCustomNraAndEnforcesAgeBounds()
    {
        var category = new ProductRuleCategory();
        category.SetFieldValue("deferred_retirals", ProductFieldValue.FromBoolean(false));
        Assert.Empty(ProductRules.CheckDeferred("GIP", category, 1));

        category.SetFieldValue("deferred_retirals", ProductFieldValue.FromBoolean(true));
        Assert.Equal(
            "Required when deferred retirals is Yes.",
            Assert.Single(ProductRules.CheckDeferred("GIP", category, 1)).Message);

        category.SetFieldValue("deferred_retirement_age", ProductFieldValue.FromNumber(50m));
        category.SetFieldValue("nra", ProductFieldValue.FromText("Custom"));
        Assert.Empty(ProductRules.CheckDeferred("GIP", category, 1));

        category.SetFieldValue("nra", ProductFieldValue.FromNumber(55m));
        Assert.Equal(
            "Must be >= NRA.",
            Assert.Single(ProductRules.CheckDeferred("GIP", category, 1)).Message);

        category.SetFieldValue("nra", ProductFieldValue.FromText("Custom"));
        category.SetFieldValue("deferred_retirement_age", ProductFieldValue.FromNumber(100m));
        Assert.Equal(
            "Must be <= 99.",
            Assert.Single(ProductRules.CheckDeferred("GIP", category, 1)).Message);
    }

    [Fact]
    public void CheckCtcRequiresNonblankDefinitionOnlyWhenEnabled()
    {
        var category = new ProductRuleCategory();
        Assert.Empty(ProductRules.CheckCtc("GLA", category, 3));
        category.SetFieldValue(
            "include_cover_to_continue",
            ProductFieldValue.FromBoolean(true));
        Assert.Equal(
            "CTC definition is required when cover to continue is Yes.",
            Assert.Single(ProductRules.CheckCtc("GLA", category, 3)).Message);
        category.SetFieldValue("ctc_definition", ProductFieldValue.FromText(" Defined "));
        Assert.Empty(ProductRules.CheckCtc("GLA", category, 3));
    }

    [Fact]
    public void CheckChoiceFieldsPreservesOrderAndSkipsNonTextOrDisabledFields()
    {
        var category = new ProductRuleCategory();
        category.SetFieldValue("choice", ProductFieldValue.FromText("invalid"));
        var specs = new[]
        {
            new FieldSpec("choice", "Choice", "Details", "text", ["A", "B"]),
            new FieldSpec(
                "disabled",
                "Disabled",
                "Details",
                "text",
                ["A"],
                enabledWhen: _ => false),
            new FieldSpec("number", "Number", "Details", "num", ["A"])
        };

        var issue = Assert.Single(ProductRules.CheckChoiceFields("GLA", specs, category, 2));
        Assert.Equal("choice", issue.Field);
        Assert.Equal("Must be one of: A, B.", issue.Message);
    }

    [Fact]
    public void VariantFromUsesPriorityNormalizationAndProductFallback()
    {
        var tile = new ProductVariantTile
        {
            LsdbType = ProductFieldValue.FromText(" unknown "),
            CiType = ProductFieldValue.FromText("Accelerator"),
            Fields = new Dictionary<string, ProductFieldValue?>
            {
                ["basis"] = ProductFieldValue.FromText("Standalone")
            },
            Product = ProductFieldValue.FromText("Education Guardian")
        };

        Assert.Equal("unknown", ProductRules.VariantFrom(tile));
        Assert.Equal(
            "guardian",
            ProductRules.VariantFrom(
                new ProductVariantTile
                {
                    Product = ProductFieldValue.FromText("Education Guardian")
                }));
        Assert.Equal(
            "custom default",
            ProductRules.VariantFrom(new ProductVariantTile(), "custom default"));
        Assert.Equal(
            "eac",
            ProductRules.VariantFrom(
                new ProductVariantTile
                {
                    Variant = ProductFieldValue.FromText("Child")
                }));
        Assert.Equal(
            "1.0",
            ProductRules.VariantFrom(
                new ProductVariantTile
                {
                    Variant = ProductFieldValue.FromNumber(1m)
                }));
    }

    [Fact]
    public void CheckNumNonnegAndBenefitDetailsPreserveOrderAndProductDifferences()
    {
        var choices = ChoiceReferenceFixture.MasterData();
        var negative = Assert.Single(ProductRules.CheckNumNonneg("GIP", 5, "amount", -1m));
        Assert.Equal("Must not be negative.", negative.Message);
        Assert.Empty(ProductRules.CheckNumNonneg("GIP", 5, "amount", null));
        Assert.Empty(ProductRules.CheckBenefitDetails("GIP", new ExtFcBenefit(), 0, choices));

        var benefit = new GipTipBenefit();
        benefit.Initial.DisabilityType = "invalid";
        benefit.Initial.Layers[0].Pct = -0.1m;
        benefit.Extended.DisabilityType = "invalid";
        benefit.Hcc.Include = "Yes";
        benefit.Hcc.PaymentPeriodMonths = 18;

        var gipIssues = ProductRules.CheckBenefitDetails("GIP", benefit, 2, choices);
        Assert.Equal(
            [
                "initial.disability_type",
                "extended.disability_type",
                "initial.layers[1].pct",
                "hcc.payment_period_months"
            ],
            gipIssues.Select(issue => issue.Field));
        Assert.Contains(
            gipIssues,
            issue => issue.Message
                == "Must be one of: Alt Occ, Any Empl, Any Occ, Any Empl (GIP's Extended Period list).");

        Assert.DoesNotContain(
            ProductRules.CheckBenefitDetails("TIP", benefit, 2, choices),
            issue => issue.Field == "extended.disability_type");
    }

    [Fact]
    public void CheckProUsesInjectedOptionsAndPreservesIssueOrder()
    {
        var masterData = new CategoryMasterData(new FakeReferenceData());
        var premiumRefund = new PremiumRefund
        {
            Period = 4,
            PremiumDefinition = "Synthetic invalid",
            SharePct = 0.5000004m,
            PctOfPremium = 0.5m,
            LossesCarriedForward = "invalid",
            ProLoading = -0.01m
        };

        var issues = ProductRules.CheckPro(premiumRefund, masterData);

        Assert.Equal(
            ["period", "premium_definition", "pct_of_premium", "losses_carried_forward", "pro_loading"],
            issues.Select(issue => issue.Field));
        Assert.Equal("Must be one of: 3, 12.", issues[0].Message);
        Assert.Equal("Must be one of: Gross Premium, Synthetic Definition.", issues[1].Message);
        Assert.Equal("Must be one of: 85, 100%.", issues[2].Message);
        Assert.Equal("Must be Yes or No.", issues[3].Message);
        Assert.Equal("PRO Loading cannot be negative.", issues[4].Message);
        Assert.All(issues, issue => Assert.Equal(("PRO", -1), (issue.Area, issue.Index)));
    }

    [Fact]
    public void CheckNumChoiceHonorsActivationRequiredAndSixDecimalComparison()
    {
        var category = new ProductRuleCategory();
        category.SetFieldValue("cover", ProductFieldValue.FromText("Single"));
        Assert.Empty(ProductRules.CheckNumChoice(
            "EDU", category, 4, "multiple", "Benefit multiple", ["0.5", "1", "1.5", "2"], "cover"));

        category.SetFieldValue("cover", ProductFieldValue.FromText("Multiple"));
        Assert.Equal(
            "Benefit multiple is required.",
            Assert.Single(ProductRules.CheckNumChoice(
                "EDU", category, 4, "multiple", "Benefit multiple", ["0.5", "1", "1.5", "2"], "cover"))
                .Message);

        category.SetFieldValue("multiple", ProductFieldValue.FromText("1.0000004"));
        Assert.Empty(ProductRules.CheckNumChoice(
            "EDU", category, 4, "multiple", "Benefit multiple", ["0.5", "1", "1.5", "2"], "cover"));
        category.SetFieldValue("multiple", ProductFieldValue.FromText("1_000"));
        Assert.Empty(ProductRules.CheckNumChoice(
            "EDU", category, 4, "multiple", "Benefit multiple", ["1000"]));

        category.SetFieldValue("multiple", ProductFieldValue.FromText("3"));
        Assert.Equal(
            "Benefit multiple must be one of: 0.5, 1, 1.5, 2.",
            Assert.Single(ProductRules.CheckNumChoice(
                "EDU", category, 4, "multiple", "Benefit multiple", ["0.5", "1", "1.5", "2"]))
                .Message);
        Assert.Empty(ProductRules.CheckNumChoice(
            "EDU", category, 4, "missing", "Optional", ["1"], requiredWhenActive: false));
    }

    [Fact]
    public void CoverTypeUsesExactMultipleValue()
    {
        var category = new ProductRuleCategory();
        category.SetFieldValue("cover_type", ProductFieldValue.FromText(" multiple "));
        Assert.False(ProductRules.CoverTypeUsesMultiple(category));
        category.SetFieldValue("cover_type", ProductFieldValue.FromText("Multiple"));
        Assert.True(ProductRules.CoverTypeUsesMultiple(category));
    }

    [Fact]
    public void OrbOptionMatchingAndMessageUsePythonFallbacks()
    {
        var choices = new[] { "500000", "0.3", "5" };

        Assert.True(ProductRules.OrbInOptions(" 0.3 ", choices));
        Assert.True(ProductRules.OrbInOptions(" foo ", [" foo "]));
        Assert.True(ProductRules.OrbInOptions(500000d, choices));
        Assert.True(ProductRules.OrbInOptions(0.3000000002d, choices));
        Assert.True(ProductRules.OrbInOptions("1_000", ["1000"]));
        Assert.True(ProductRules.OrbInOptions(1000, ["1_000"]));
        Assert.True(ProductRules.OrbInOptions(double.PositiveInfinity, ["+Infinity"]));
        Assert.False(ProductRules.OrbInOptions(null, choices));
        Assert.False(ProductRules.OrbInOptions(" ", choices));
        Assert.False(ProductRules.OrbInOptions("not numeric", choices));

        Assert.Equal("Must be one of: 500000, 0.3, 5.", ProductRules.OrbOptionsMsg(choices));
        Assert.Equal(
            "Select a value from the list.",
            ProductRules.OrbOptionsMsg(Enumerable.Range(0, 13).Select(value => value.ToString()).ToArray()));
    }

    [Fact]
    public void CheckOrbFieldsUsesMetadataOrderAndSkipsGatedOrFreeFields()
    {
        var orbData = new OrbMasterData(new FakeOrbReferenceData(
        [
            new("benefit_structure", "dropdown", "STRUCTURE", "", "", ""),
            new("specified_date_day", "dropdown", "DAYS", "", "", ""),
            new("rand_or_multiple", "dropdown", "RAND_MULTIPLE", "", "", ""),
            new("max_total_flex_cover", "conditional_dropdown", null, "", "", ""),
            new("flexible_increments_allowed", "dropdown", "YES_NO", "", "", ""),
            new("max_level_change", "numeric_free", null, "", "", "")
        ],
        [
            new("STRUCTURE", ["Optional Insurance with Flex Options"]),
            new("DAYS", ["1", "15"]),
            new("RAND_MULTIPLE", ["Multiple", "Rand Amount"]),
            new("MULTIPLE_OPTIONS", ["1", "2"]),
            new("YES_NO", ["Yes", "No"])
        ]));
        var category = new ProductRuleCategory();
        category.SetFieldValue("include_orb", ProductFieldValue.FromText("ORB"));
        var detail = new TenderTool.Domain.Orb.OrbProductDetail
        {
            RandOrMultiple = "Multiple",
            MaxTotalFlexCover = 3
        };

        var gatedIssues = ProductRules.CheckOrbFields("GLA", detail, 7, category, orbData);

        Assert.Equal(
            ["benefit_structure", "max_total_flex_cover"],
            gatedIssues.Select(issue => issue.Field));
        Assert.Equal("Must be one of: Optional Insurance with Flex Options.", gatedIssues[0].Message);
        Assert.Equal("Must be one of: 1, 2.", gatedIssues[1].Message);

        detail.BenefitStructure = "Optional Insurance with Flex Options";
        detail.AgeDefinition = "Specified Date";
        var enabledIssues = ProductRules.CheckOrbFields("GLA", detail, 7, category, orbData);
        Assert.Equal(
            ["specified_date_day", "max_total_flex_cover", "flexible_increments_allowed"],
            enabledIssues.Select(issue => issue.Field));

        category.SetFieldValue("include_orb", ProductFieldValue.FromText(" No "));
        Assert.Empty(ProductRules.CheckOrbFields("GLA", detail, 7, category, orbData));
        Assert.Empty(ProductRules.CheckOrbFields("GLA", detail, 7, null, orbData));
        Assert.Empty(ProductRules.CheckOrbFields("GLA", new object(), 7, category, orbData));

        var emptyConditionalData = new OrbMasterData(new FakeOrbReferenceData(
            [new("max_total_flex_cover", "conditional_dropdown", null, "", "", "")],
            []));
        Assert.Empty(ProductRules.CheckOrbFields("GLA", detail, 7, category, emptyConditionalData));
    }

    private sealed class FakeReferenceData : ICategoryReferenceData
    {
        private readonly List<CategoryDropdownOption> _options =
        [
            new("NRA_CHOICES", "60", 0),
            new("NRA_CHOICES", "65", 1),
            new("NRA_CHOICES", "Custom", 2),
            new("NRA_CHOICES_GIPTIP", "55", 0),
            new("NRA_CHOICES_GIPTIP", "60", 1),
            new("NRA_CHOICES_GIPTIP", "Custom NRA", 2),
            new("PRO_PERIOD", "12", 0),
            new("PRO_PERIOD", "3", 1),
            new("PRO_PREMIUM_DEFINITION", "Gross Premium", 0),
            new("PRO_PREMIUM_DEFINITION", "Synthetic Definition", 1),
            new("PRO_SHARE_PCT", "50", 0),
            new("PRO_SHARE_PCT", "60", 1),
            new("PRO_PCT_OF_PREMIUM", "85", 0),
            new("PRO_PCT_OF_PREMIUM", "100", 1),
            new("YES_NO", "Yes", 0),
            new("YES_NO", "No", 1)
        ];

        public IReadOnlyList<CategoryFieldReference> GetFields() => [];
        public IReadOnlyList<CategoryDetailFieldReference> GetDetailFields() => [];
        public IReadOnlyList<CategoryDropdownOption> GetDropdownOptions() => _options;
        public IReadOnlyList<CategoryKeyedCap> GetKeyedCaps() => [];
        public IReadOnlyList<CategoryCrossFieldRule> GetCrossFieldRules() => [];
    }

    private sealed class FakeOrbReferenceData : IOrbMasterReferenceData
    {
        private readonly IReadOnlyList<OrbFieldInfo> _fields;
        private readonly IReadOnlyList<OrbOptionGroup> _groups;

        public FakeOrbReferenceData(
            IReadOnlyList<OrbFieldInfo> fields,
            IReadOnlyList<OrbOptionGroup> groups)
        {
            _fields = fields;
            _groups = groups;
        }

        public IReadOnlyList<OrbFieldInfo> GetFields() => _fields;

        public IReadOnlyList<OrbOptionGroup> GetOptionGroups() => _groups;
    }
}
