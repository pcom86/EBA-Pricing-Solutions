#nullable enable

using TenderTool.Domain.Benefits;
using TenderTool.Domain.Core;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Quotes;
using TenderTool.Domain.Rules;
using TenderTool.Infrastructure.Persistence;

namespace TenderTool.Tests.Persistence;

public sealed class BenefitImplementationGuardTests
{
    [Fact]
    public void NewBenefitImplementationsRequireAReviewedSemanticContract()
    {
        var known = new HashSet<Type>
        {
            typeof(GipTipBenefit), typeof(ExtFcBenefit), typeof(OrbProductDetail), typeof(MemberDataBenefit)
        };
        var discovered = typeof(IBenefitValue).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(IBenefitValue).IsAssignableFrom(type)).ToHashSet();
        var missing = discovered.Except(known).Select(type => type.FullName).Order(StringComparer.Ordinal).ToArray();
        Assert.True(missing.Length == 0,
            "Quote.Benefits has implementations without a semantic contract: " + string.Join(", ", missing));
        Assert.True(known.SetEquals(discovered), "Quote.Benefits implementation inventory is outdated.");
    }

    [Fact]
    public void MemberDataBenefitPersistenceIsExplicitlyRejected()
    {
        var state = new AppState();
        var category = state.AddCategory("Synthetic")!.Id;
        state.ActiveQuote.Benefits.SetBenefitCell("GLA", category, new MemberDataBenefit
        {
            Nra = MemberNraSetting.FromNumber(65), DeferredRetirals = true, DeferredRetirementAge = 68
        });

        var error = Assert.Throws<InvalidDataException>(() => new StatePersistence().SaveStateToDocument(state));
        Assert.Contains(nameof(MemberDataBenefit), error.Message);
    }

    [Fact]
    public void ProgrammaticMemberDataBenefitCopiesWithBenefitSource()
    {
        var state = new AppState();
        var category = state.AddCategory("Synthetic")!.Id;
        var source = state.ActiveQuote;
        var value = new MemberDataBenefit
        {
            Nra = MemberNraSetting.FromNumber(65), DeferredRetirals = true, DeferredRetirementAge = 68
        };
        source.Benefits.SetBenefitCell("GLA", category, value);

        var copy = state.DuplicateActiveQuote();
        Assert.Equal(value, copy.Benefits.GetBenefitCell("GLA", category));
        state.SetActive(0);
        var benefitPort = state.AddQuotePorted(source, null);
        Assert.Equal(value, benefitPort.Benefits.GetBenefitCell("GLA", category));
        state.SetActive(0);
        var memberPort = state.AddQuotePorted(null, source);
        Assert.Null(memberPort.Benefits.GetBenefitCell("GLA", category));
    }
}
