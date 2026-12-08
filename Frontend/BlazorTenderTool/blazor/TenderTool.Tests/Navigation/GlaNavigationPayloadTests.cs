#nullable enable

using System.Reflection;
using Microsoft.AspNetCore.Components;
using TenderTool.Domain.Orb;
using TenderTool.Domain.Products;
using TenderTool.Domain.Rules;
using TenderTool.Web.Components.Benefits;
using TenderTool.Web.Components.Pages;

namespace TenderTool.Tests.Navigation;

public sealed class GlaNavigationPayloadTests
{
    [Fact]
    public async Task FocusedNumericFieldIsCommittedIntoNavigationSnapshot()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync(withOrb: true);
        var persistence = AutosaveEditPayloadTests.Capture(fixture);
        var category = fixture.State.AddCategory("Synthetic")!;
        fixture.State.ActiveQuote.SetAllocated("GLA", category.Id, true);
        await fixture.RenderAsync<GlaEditor>();
        var field = fixture.Components<BenefitField>().Single(item => item.Field.Key == "benefit_multiple");
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(field, "TrackNumberDraftAsync",
            new ChangeEventArgs { Value = "4.625" }));

        Assert.True(await fixture.NavigateAsync("setup", isIntercepted: false));
        var restored = await AutosaveEditPayloadTests.ReadSnapshot(fixture, persistence);
        var benefit = Assert.IsAssignableFrom<IProductRuleCategory>(restored.ActiveQuote.Benefit("GLA", category.Id));
        Assert.True(benefit.TryGetFieldValue("benefit_multiple", out var value));
        Assert.Equal(4.625m, value!.Value.NumberValue);
    }

    [Fact]
    public async Task FocusedChoiceIsCommittedIntoNavigationSnapshot()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync(withOrb: true);
        var persistence = AutosaveEditPayloadTests.Capture(fixture);
        var category = fixture.State.AddCategory("Synthetic")!;
        fixture.State.ActiveQuote.SetAllocated("GLA", category.Id, true);
        await fixture.RenderAsync<GlaEditor>();
        var field = fixture.Components<BenefitField>().Single(item => item.Field.Key == "cover_type");
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(field, "TrackTextDraftAsync",
            new ChangeEventArgs { Value = "Cover in member data" }));

        Assert.True(await fixture.NavigateAsync("setup", isIntercepted: false));
        var restored = await AutosaveEditPayloadTests.ReadSnapshot(fixture, persistence);
        var benefit = Assert.IsAssignableFrom<IProductRuleCategory>(restored.ActiveQuote.Benefit("GLA", category.Id));
        Assert.True(benefit.TryGetFieldValue("cover_type", out var value));
        Assert.Equal("Cover in member data", value!.Value.TextValue);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FocusedOrbTableFieldIsCommittedIntoNavigationSnapshot(bool age)
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync(withOrb: true);
        var persistence = AutosaveEditPayloadTests.Capture(fixture);
        var category = fixture.State.AddCategory("Synthetic")!;
        fixture.State.ActiveQuote.SetAllocated("GLA", category.Id, true);
        var benefit = Assert.IsAssignableFrom<IProductRuleCategory>(fixture.State.ActiveQuote.Benefit("GLA", category.Id));
        benefit.SetFieldValue("include_orb", ProductFieldValue.FromText("ORB"));
        fixture.State.ActiveQuote.Benefits.SetBenefitDetail("GLA", category.Id,
            new OrbProductDetail { BenefitStructure = "Optional Insurance with Flex Options" });
        await fixture.RenderAsync<GlaEditor>();
        var detail = fixture.Component<OrbDetailEditor>();
        await fixture.DispatchAsync(() =>
        {
            detail.GetType().GetMethod(age ? "SetAgeInput" : "SetFlexInput",
                BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(detail, [0, new ChangeEventArgs { Value = age ? "37" : "3.125" }]);
            return Task.CompletedTask;
        });

        Assert.True(await fixture.NavigateAsync("setup", isIntercepted: false));
        var restored = await AutosaveEditPayloadTests.ReadSnapshot(fixture, persistence);
        var orb = Assert.IsType<OrbProductDetail>(restored.ActiveQuote.Benefits.GetBenefitDetail("GLA", category.Id));
        if (age) Assert.Equal(37m, orb.AgeBands[0].StartAge);
        else Assert.Equal(3.125m, orb.FlexCategories[0].Multiple);
    }
}
