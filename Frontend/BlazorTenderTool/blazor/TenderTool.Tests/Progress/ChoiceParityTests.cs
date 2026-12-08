#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Rules;

namespace TenderTool.Tests.Progress;

public sealed class ChoiceParityTests
{
    [Fact]
    public async Task RealMasterDataMatchesOracleAndProjectsTheSameMemberChoices()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        var master = new CategoryMasterData(references);
        foreach (var group in ChoiceReferenceFixture.Options.GroupBy(option => option.OptionGroup))
        {
            Assert.Equal(group.Select(option => option.Value), master.Options(group.Key));
        }

        var choices = new MemberChoiceOptions(master);
        Assert.Equal(master.Options("MEMBER_GENDER"), choices.Genders);
        Assert.Equal(master.Options("MEMBER_STATUS"), choices.Statuses);
        Assert.Equal(master.Options("MEMBER_JUDGEMENT"), choices.Judgements.Skip(1));
        Assert.Equal(string.Empty, choices.Judgements[0]);

        foreach (var gender in choices.Genders)
        {
            var row = ValidMember(gender, "A");
            Assert.DoesNotContain(MemberData.ValidateCensus([row], new DateOnly(2026, 1, 1), master),
                issue => issue.Field == "gender");
        }
        foreach (var status in choices.Statuses)
        {
            var row = ValidMember("M", status);
            Assert.DoesNotContain(MemberData.ValidateCensus([row], new DateOnly(2026, 1, 1), master),
                issue => issue.Field == "status");
        }
        foreach (var flag in choices.Judgements)
        {
            var row = ValidMember("M", "A");
            row.DobFlag = flag;
            row.SalFlag = flag;
            Assert.DoesNotContain(MemberData.ValidateCensus([row], new DateOnly(2026, 1, 1), master),
                issue => issue.Field is "dob_flag" or "sal_flag");
        }
    }

    [Fact]
    public async Task OfferedBenefitChoicesAreAcceptedByBothProducts()
    {
        var master = new CategoryMasterData(await LocalProductReferenceTests.LoadRealAsync());
        var choices = new BenefitDetailOptions(master);
        foreach (var code in new[] { "GIP", "TIP" })
        {
            foreach (var value in choices.DisabilityTypes)
                AssertAccepted(code, master, benefit => benefit.Initial.DisabilityType = value);
            foreach (var value in choices.InitialPeriods)
                AssertAccepted(code, master, benefit => benefit.Initial.InitialPeriod = value);
            foreach (var value in choices.YesNo)
            {
                AssertAccepted(code, master, benefit => benefit.Initial.WaiverIncluded = value);
                AssertAccepted(code, master, benefit => benefit.Hcc.Include = value);
            }
            foreach (var value in choices.WaiverPctSpecified)
                AssertAccepted(code, master, benefit => benefit.WaiverPctSpecified = value);
            foreach (var value in choices.HccPaymentPeriods)
                AssertAccepted(code, master, benefit => benefit.Hcc.PaymentPeriodMonths = value);
            foreach (var value in choices.PaymentTypes)
                AssertAccepted(code, master, benefit => benefit.Hcc.PaymentType = value);
            foreach (var value in choices.EscalationTypes)
                AssertAccepted(code, master, benefit => benefit.Hcc.EscalationType = value);
        }
        foreach (var value in choices.ExtendedDisabilityTypes)
            AssertAccepted("GIP", master, benefit => benefit.Extended.DisabilityType = value);
    }

    [Theory]
    [InlineData("GIP")]
    [InlineData("TIP")]
    public async Task InvalidInitialPeriodUsesPythonOracleMessage(string code)
    {
        var master = new CategoryMasterData(await LocalProductReferenceTests.LoadRealAsync());
        var benefit = new GipTipBenefit();
        benefit.Initial.InitialPeriod = "36 months";
        var issue = Assert.Single(ProductRules.CheckBenefitDetails(code, benefit, 0, master));
        Assert.Equal("initial.initial_period", issue.Field);
        Assert.Equal(
            "Must be one of: 6 months, 9 months, 12 months, 15 months, 18 months, 21 months, 24 months.",
            issue.Message);
    }

    [Fact]
    public async Task UnsupportedMemberValuesAreRejectedButPastedJudgementsAreCleared()
    {
        var master = new CategoryMasterData(await LocalProductReferenceTests.LoadRealAsync());
        var row = ValidMember("X", "X");
        row.DobFlag = "unexpected pasted flag";
        row.SalFlag = "unexpected pasted flag";

        var issues = MemberData.ValidateCensus([row], new DateOnly(2026, 1, 1), master);

        Assert.Contains(issues, issue => issue.Field == "gender");
        Assert.Contains(issues, issue => issue.Field == "status");
        Assert.Equal(string.Empty, row.DobFlag);
        Assert.Equal(string.Empty, row.SalFlag);
    }

    [Fact]
    public async Task UnsupportedChangesFailInsteadOfChangingSavedValueSemantics()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        var removed = references with
        {
            Dropdowns = references.Dropdowns.Where(option =>
                option.OptionGroup != "MEMBER_GENDER" || option.Value != "F").ToArray()
        };
        var added = references with
        {
            Dropdowns = references.Dropdowns.Append(new CategoryDropdownOption(
                "MEMBER_STATUS", "OTHER", 99)).ToArray()
        };
        var duplicateOrder = references with
        {
            Dropdowns = references.Dropdowns.Select(option =>
                option.OptionGroup == "MEMBER_GENDER" && option.Value == "F"
                    ? option with { SortOrder = 0 }
                    : option).ToArray()
        };

        Assert.Throws<InvalidDataException>(() => new MemberChoiceOptions(new CategoryMasterData(removed)));
        Assert.Throws<InvalidDataException>(() => new MemberChoiceOptions(new CategoryMasterData(added)));
        Assert.Throws<InvalidDataException>(() => new MemberChoiceOptions(new CategoryMasterData(duplicateOrder)));
    }

    [Fact]
    public async Task SavedMemberAndBenefitChoicesRoundTripWithoutChangingRepresentation()
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection().AddLocalProducts(references).BuildServiceProvider();
        var registry = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(registry);
        var member = ValidMember("F", "DB");
        member.DobFlag = "Allow";
        state.ActiveQuote.Members.SetSheetRows(MemberData.MasterSheet, [member]);
        var category = new CategoryId(1000);
        var benefit = new GipTipBenefit();
        benefit.Initial.DisabilityType = "Alt Occ, Own Empl";
        benefit.Hcc.PaymentPeriodMonths = 24;
        state.ActiveQuote.Benefits.SetBenefitDetail("GIP", category, benefit);
        var persistence = new StatePersistence(registry);

        var restored = await persistence.LoadStateBytesAsync(await persistence.SaveStateBytesAsync(state));

        var savedMember = Assert.Single(restored.ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet));
        Assert.Equal(("F", "DB", "Allow"), (savedMember.Gender, savedMember.Status, savedMember.DobFlag));
        var savedBenefit = Assert.IsType<GipTipBenefit>(
            restored.ActiveQuote.Benefits.GetBenefitDetail("GIP", category));
        Assert.Equal("Alt Occ, Own Empl", savedBenefit.Initial.DisabilityType);
        Assert.Equal(24, savedBenefit.Hcc.PaymentPeriodMonths);
        var master = new CategoryMasterData(references);
        Assert.DoesNotContain(MemberData.ValidateCensus([savedMember], new DateOnly(2026, 1, 1), master),
            issue => issue.Field is "gender" or "status");
        Assert.Empty(ProductRules.CheckBenefitDetails("GIP", savedBenefit, 0, master));
    }

    private static MemberRow ValidMember(string gender, string status) => new()
    {
        Name = "Synthetic member",
        MemberId = "synthetic",
        Gender = gender,
        Status = status,
        Dob = "1985-01-01",
        Salary = 50000,
        DateOfDisability = status == "DB" ? "2025-01-01" : ""
    };

    private static void AssertAccepted(string code, CategoryMasterData master, Action<GipTipBenefit> edit)
    {
        var benefit = new GipTipBenefit();
        edit(benefit);
        Assert.Empty(ProductRules.CheckBenefitDetails(code, benefit, 0, master));
    }
}
