#nullable enable

using TenderTool.Application.Quotes;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Domain.Schemes;
using TenderTool.Tests.Import;

namespace TenderTool.Tests.Quotes;

public sealed class QuoteServiceTests
{
    [Fact]
    public void AddQuoteDelegatesToDomainAndActivatesIt()
    {
        var state = new AppState();
        var service = new QuoteService(state);

        var result = service.TryAddQuote();

        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        Assert.Equal(2, service.Quotes.Count);
        Assert.Equal(1, service.ActiveIndex);
        Assert.Equal("Quote 2", service.ActiveQuote.Name);
    }

    [Theory]
    [InlineData("add")]
    [InlineData("duplicate")]
    [InlineData("port")]
    public void AddQuoteReturnsUsefulFailureAtMaximum(string operation)
    {
        var state = new AppState();
        var service = new QuoteService(state);

        while (service.CanAddQuote)
        {
            service.TryAddQuote();
        }

        var activeBefore = state.ActiveQuote;
        var result = operation switch
        {
            "duplicate" => service.TryDuplicateActiveQuote(),
            "port" => service.TryAddPortedQuote(-1, -1),
            _ => service.TryAddQuote()
        };

        Assert.False(result.Succeeded);
        Assert.Equal($"A maximum of {TenderState.MaxQuotes} quotes is allowed.", result.Error);
        Assert.Same(activeBefore, state.ActiveQuote);
        Assert.Equal(
            TenderState.MaxQuotes,
            service.Quotes.Count);
    }

    [Fact]
    public void RenameExposesValidationFailureWithoutChangingQuote()
    {
        var service = new QuoteService(
            new AppState());

        var result = service.TryRenameActiveQuote(
            "   ");

        Assert.False(result.Succeeded);
        Assert.Equal("Quote name cannot be blank.", result.Error);
        Assert.Equal("Quote 1", service.ActiveQuote.Name);
    }

    [Fact]
    public void RenameActiveQuoteSucceeds()
    {
        var service = new QuoteService(
            new AppState());

        var result = service.TryRenameActiveQuote(
            "  Renewal  ");

        Assert.True(result.Succeeded);
        Assert.Equal("Renewal", service.ActiveQuote.Name);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(99)]
    public void DeleteRefusesToRemoveFinalQuote(int index)
    {
        var service = new QuoteService(
            new AppState());

        var result = service.TryDeleteQuote(index);

        Assert.False(result.Succeeded);
        Assert.Equal("At least one quote must remain.", result.Error);
        Assert.Single(service.Quotes);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void DeleteReturnsFailureForInvalidIndexWithoutChangingState(int index)
    {
        var state = new AppState();
        state.AddQuote();
        state.SetActive(0);
        var service = new QuoteService(state);
        var quotesBefore = service.Quotes.ToArray();
        var activeBefore = service.ActiveQuote;

        var result = service.TryDeleteQuote(index);

        Assert.False(result.Succeeded);
        Assert.Equal("The selected quote does not exist.", result.Error);
        Assert.Equal(quotesBefore, service.Quotes);
        Assert.Same(activeBefore, service.ActiveQuote);
        Assert.Equal(0, service.ActiveIndex);
    }

    [Fact]
    public void DeleteQuoteDelegatesToDomainAndKeepsActiveIndexValid()
    {
        var state = new AppState();
        state.AddQuote();
        var activeQuote = state.AddQuote();
        var service = new QuoteService(state);

        var result = service.TryDeleteQuote(0);

        Assert.True(result.Succeeded);
        Assert.Equal(2, service.Quotes.Count);
        Assert.Same(activeQuote, service.ActiveQuote);
        Assert.Equal(1, service.ActiveIndex);
        Assert.InRange(service.ActiveIndex, 0, service.Quotes.Count - 1);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(99)]
    public void SwitchReturnsFailureForInvalidQuote(int index)
    {
        var state = new AppState();
        state.AddQuote();

        var service = new QuoteService(state);
        var activeBefore = service.ActiveQuote;

        var result = service.TrySwitchQuote(index);

        Assert.False(result.Succeeded);
        Assert.Equal("The selected quote does not exist.", result.Error);
        Assert.Same(activeBefore, service.ActiveQuote);
        Assert.Equal(1, state.ActiveIndex);
    }

    [Fact]
    public void PortedQuoteCanCopyBenefitsAndMembersFromDifferentQuotes()
    {
        var state = new AppState(CtrExportTestData.CreateProducts());
        state.AddCategory("Shared category");
        var category = new CategoryId(CategoryId.FirstCode);
        var benefitSource = state.ActiveQuote;
        benefitSource.SetAllocated("GLA", category, true);
        benefitSource.SetLocked("GLA", category, true);
        benefitSource.SetVariant("LSDB", "accelerator");
        benefitSource.SetAllocated("LSDB", category, true);
        benefitSource.SchemeCodes["GLA"] = "benefit-code";
        benefitSource.PreferredVariants["LSDB"] = "accelerator";
        Assert.IsAssignableFrom<IProductRuleCategory>(benefitSource.Benefit("GLA", category))
            .SetFieldValue("cover_type", ProductFieldValue.FromText("Flat"));
        benefitSource.Benefits.SetBenefitCell("GIP", category,
            new GipTipBenefit { Initial = new PeriodDef { DisabilityType = "Benefit source" } });
        benefitSource.Benefits.SetBenefitDetail("Extended Family Cover", category,
            new ExtFcBenefit { ExtParentsSelected = "Benefit detail" });
        benefitSource.PremiumRefund.Enabled = true;
        benefitSource.PremiumRefund.LossesCarriedForward = string.Empty;
        benefitSource.PremiumRefund.Applies["synthetic"] = true;
        var memberSource = state.AddQuotePorted(null,
            new Quote("Members", members: new MemberCensus(["member-1"])));
        memberSource.Members.SetSheetRows("Member Data",
            [new MemberRow { Name = "Member source", MemberRowId = "row-member" }]);
        var activeSource = state.AddQuote();
        activeSource.SetScheme(new Scheme
        {
            Details = new SchemeDetails { SchemeName = "Currently active Scheme" }
        });
        var service = new QuoteService(state);

        var result = service.TryAddPortedQuote(0, 1);
        Assert.True(result.Succeeded);
        var ported = service.ActiveQuote;
        Assert.Equal("Quote 4", ported.Name);
        Assert.Equal(3, service.ActiveIndex);
        Assert.Equal(activeSource.Scheme, ported.Scheme);
        Assert.True(ported.IsAllocated("GLA", category));
        Assert.True(ported.IsLocked("GLA", category));
        Assert.Equal("benefit-code", ported.SchemeCodes["GLA"]);
        Assert.Equal("accelerator", ported.PreferredVariants["LSDB"]);
        Assert.Equal("accelerator", ported.Selection!.Variant("LSDB"));
        Assert.Equal("Flat", ReadProductText(ported, category, "cover_type"));
        Assert.Equal("Benefit source",
            Assert.IsType<GipTipBenefit>(ported.Benefits.GetBenefitCell("GIP", category))
                .Initial.DisabilityType);
        Assert.Equal("Benefit detail",
            Assert.IsType<ExtFcBenefit>(ported.Benefits.GetBenefitDetail("Extended Family Cover", category))
                .ExtParentsSelected);
        AssertPremiumRefund(benefitSource.PremiumRefund, ported.PremiumRefund);
        Assert.NotSame(benefitSource.PremiumRefund.Applies, ported.PremiumRefund.Applies);
        Assert.Equal(["member-1"], ported.Members.MemberReferences);
        Assert.Equal("Member source", Assert.Single(ported.Members.GetSheetRows("Member Data")).Name);
        Assert.Equal(memberSource.Members.Lineage!.QuoteDatasetId,
            ported.Members.Lineage!.DerivedFromDatasetId);
        Assert.NotSame(memberSource.Members.GetSheetRows("Member Data")[0],
            ported.Members.GetSheetRows("Member Data")[0]);
        Assert.Empty(benefitSource.Members.GetSheetRows("Member Data"));
        ported.PremiumRefund.Applies["synthetic"] = false;
        Assert.True(benefitSource.PremiumRefund.Applies["synthetic"]);
        ported.Members.GetSheetRows("Member Data")[0].Name = "Edited destination";
        Assert.Equal("Member source", memberSource.Members.GetSheetRows("Member Data")[0].Name);
    }

    [Fact]
    public void FreshPortChoicesKeepTheOtherDimensionAndUnavailableAllocations()
    {
        var state = new AppState(CtrExportTestData.CreateProducts());
        var category = new CategoryId(CategoryId.FirstCode);
        var source = state.ActiveQuote;
        source.SetAllocated("Accidental Death", category, true);
        source.Members.SetSheetRows("Member Data",
            [new MemberRow { Name = "Member source" }]);
        var service = new QuoteService(state);

        Assert.True(service.TryAddPortedQuote(0, null).Succeeded);
        Assert.True(service.ActiveQuote.IsAllocated("Accidental Death", category));
        Assert.Empty(service.ActiveQuote.Members.GetSheetRows("Member Data"));
        Assert.True(service.TryAddPortedQuote(null, 0).Succeeded);
        Assert.Empty(service.ActiveQuote.CategoryState.AllocatedProductCodes);
        Assert.Equal("Member source",
            Assert.Single(service.ActiveQuote.Members.GetSheetRows("Member Data")).Name);
    }

    private static string? ReadProductText(Quote quote, CategoryId category, string field)
    {
        var benefit = Assert.IsAssignableFrom<IProductRuleCategory>(quote.Benefit("GLA", category));
        Assert.True(benefit.TryGetFieldValue(field, out var value));
        return value?.TextValue;
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(99, null)]
    [InlineData(null, -1)]
    [InlineData(null, 99)]
    public void InvalidPortSourceReturnsFailure(
        int? benefitsFrom,
        int? membersFrom)
    {
        var service = new QuoteService(
            new AppState());

        var countBefore = service.Quotes.Count;

        var result = service.TryAddPortedQuote(
            benefitsFrom,
            membersFrom);

        Assert.False(result.Succeeded);
        Assert.Equal(
            benefitsFrom is not null
                ? "The benefit source quote does not exist."
                : "The member source quote does not exist.",
            result.Error);
        Assert.Equal(
            countBefore,
            service.Quotes.Count);
    }

    [Fact]
    public void SwitchingQuoteUpdatesTheSharedAppState()
    {
        var state = new AppState();
        state.AddQuote();
        var service = new QuoteService(state);

        var result = service.TrySwitchQuote(0);

        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        Assert.Equal(0, state.ActiveIndex);
        Assert.Same(state.Quotes[0], service.ActiveQuote);
    }

    [Fact]
    public void PremiumRefundEditsRemainQuoteSpecificWhenSwitchingQuotes()
    {
        var state = new AppState();
        var first = state.ActiveQuote;
        var category = new CategoryId(CategoryId.FirstCode);
        var benefit = PrepareFirstQuote(first, category);
        var second = state.AddQuote();
        second.PremiumRefund = CreateSecondPremiumRefund();
        var service = new QuoteService(state);
        Assert.True(service.TrySwitchQuote(0).Succeeded);
        var updated = CreateEditedPremiumRefund(first.PremiumRefund);
        first.PremiumRefund = updated;

        Assert.True(service.TrySwitchQuote(1).Succeeded);
        AssertPremiumRefund(second.PremiumRefund, service.ActiveQuote.PremiumRefund);
        Assert.NotSame(first.PremiumRefund.Applies, second.PremiumRefund.Applies);
        Assert.True(service.TrySwitchQuote(0).Succeeded);
        AssertPremiumRefund(updated, service.ActiveQuote.PremiumRefund);
        Assert.True(first.IsAllocated("GLA", category));
        Assert.True(first.IsLocked("GLA", category));
        Assert.Same(benefit, first.Benefits.GetBenefitCell("GIP", category));
        Assert.Equal("Synthetic first benefit", benefit.Initial.DisabilityType);
    }

    [Fact]
    public void DuplicationCopiesStateAndBranchesMemberLineage()
    {
        var state = new AppState();
        var source = state.ActiveQuote;
        source.PremiumRefund.Enabled = true;
        var service = new QuoteService(state);

        var result = service.TryDuplicateActiveQuote();

        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        Assert.Equal("Quote 2", state.ActiveQuote.Name);
        Assert.Equal(1, state.ActiveIndex);
        Assert.NotSame(source.Members, state.ActiveQuote.Members);
        Assert.NotSame(source.Benefits, state.ActiveQuote.Benefits);
        Assert.True(state.ActiveQuote.PremiumRefund.Enabled);
        state.ActiveQuote.PremiumRefund.Enabled = false;
        Assert.True(source.PremiumRefund.Enabled);
        Assert.NotEqual(source.Members.Lineage!.QuoteDatasetId, state.ActiveQuote.Members.Lineage!.QuoteDatasetId);
        Assert.Equal(source.Members.Lineage.QuoteDatasetId, state.ActiveQuote.Members.Lineage.DerivedFromDatasetId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CopiedQuoteEditsDoNotChangeNestedSourceData(bool port)
    {
        var state = new AppState();
        var source = state.ActiveQuote;
        var category = new CategoryId(CategoryId.FirstCode);
        var benefit = new GipTipBenefit();
        benefit.Initial.DisabilityType = "Original benefit";
        source.Benefits.SetBenefitCell("GIP", category, benefit);
        source.Members.SetSheetRows("Synthetic sheet", [new MemberRow { Name = "Synthetic source" }]);
        var service = new QuoteService(state);

        var result = port
            ? service.TryAddPortedQuote(0, 0)
            : service.TryDuplicateActiveQuote();

        Assert.True(result.Succeeded);
        var copiedBenefit = Assert.IsType<GipTipBenefit>(
            service.ActiveQuote.Benefits.GetBenefitCell("GIP", category));
        Assert.Equal("Original benefit", copiedBenefit.Initial.DisabilityType);
        var copiedMember = Assert.Single(service.ActiveQuote.Members.GetSheetRows("Synthetic sheet"));
        Assert.Equal("Synthetic source", copiedMember.Name);
        copiedBenefit.Initial.DisabilityType = "Edited benefit";
        copiedMember.Name = "Edited synthetic member";
        Assert.Equal("Original benefit", benefit.Initial.DisabilityType);
        Assert.Equal("Synthetic source", Assert.Single(source.Members.GetSheetRows("Synthetic sheet")).Name);
    }

    private static void AssertPremiumRefund(PremiumRefund expected, PremiumRefund actual)
    {
        Assert.Equal(expected.Enabled, actual.Enabled);
        Assert.Equal(expected.Period, actual.Period);
        Assert.Equal(expected.PremiumDefinition, actual.PremiumDefinition);
        Assert.Equal(expected.SharePct, actual.SharePct);
        Assert.Equal(expected.PctOfPremium, actual.PctOfPremium);
        Assert.Equal(expected.LossesCarriedForward, actual.LossesCarriedForward);
        Assert.Equal(expected.ProLoading, actual.ProLoading);
        Assert.Equal(expected.Applies.OrderBy(item => item.Key), actual.Applies.OrderBy(item => item.Key));
    }

    private static GipTipBenefit PrepareFirstQuote(Quote quote, CategoryId category)
    {
        quote.SetAllocated("GLA", category, true);
        quote.SetLocked("GLA", category, true);
        var benefit = new GipTipBenefit();
        benefit.Initial.DisabilityType = "Synthetic first benefit";
        quote.Benefits.SetBenefitCell("GIP", category, benefit);
        quote.PremiumRefund.Applies["legacy"] = true;
        return benefit;
    }

    private static PremiumRefund CreateSecondPremiumRefund() =>
        new()
        {
            Enabled = true,
            Period = 5,
            PremiumDefinition = "Gross Premium Less CO and Cost of PRO",
            SharePct = 0.25m,
            PctOfPremium = 0.75m,
            LossesCarriedForward = "No",
            ProLoading = 0.07m,
            Applies = new Dictionary<string, bool>
            {
                ["GLA"] = false, ["LSDB"] = true, ["CI"] = false,
                ["GIP"] = true, ["FC"] = false, ["TIP"] = true, ["legacy"] = false
            }
        };

    private static PremiumRefund CreateEditedPremiumRefund(PremiumRefund source)
    {
        var updated = source with
        {
            Enabled = true,
            Period = 4,
            PremiumDefinition = "Gross Premium",
            SharePct = 0.5m,
            PctOfPremium = 0.85m,
            LossesCarriedForward = "No",
            ProLoading = 0.025m,
            Applies = new Dictionary<string, bool>(source.Applies, StringComparer.Ordinal)
        };
        updated.Applies["GLA"] = false;
        return updated;
    }
}
