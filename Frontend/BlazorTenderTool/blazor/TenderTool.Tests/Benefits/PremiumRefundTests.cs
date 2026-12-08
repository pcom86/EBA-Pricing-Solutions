#nullable enable

using TenderTool.Domain.Benefits;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TenderTool.Domain.Rules;
using TenderTool.Tests.Progress;
using TenderTool.Web.Components.Pages;
using TenderTool.Web.Validation;

namespace TenderTool.Tests.Benefits;

public sealed class PremiumRefundTests
{
    [Fact]
    public async Task InvalidPremiumRefundFieldsRenderAndClearFromCurrentQuote()
    {
        var master = new CategoryMasterData(await LocalProductReferenceTests.LoadRealAsync());
        using var services = new ServiceCollection().AddLogging().AddSingleton(master)
            .AddScoped<ValidationState>()
            .AddSingleton<NavigationManager>(new TenderTool.Tests.Navigation.TestNavigationManager())
            .AddSingleton<Microsoft.JSInterop.IJSRuntime>(new TenderTool.Tests.Navigation.EditorNavigationFixture.FakeJavaScript())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        async Task<string> Render(PremiumRefund value) => await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<PremiumRefundEditor>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["PremiumRefund"] = value }));
            return result.ToHtmlString();
        });

        var invalid = new PremiumRefund { Enabled = true, Period = null, PremiumDefinition = "Invalid", ProLoading = -1m };
        var html = await Render(invalid);
        foreach (var id in new[] { "period", "definition", "loading" })
        {
            var element = System.Text.RegularExpressions.Regex.Match(html,
                $"""<(?:input|select)[^>]*id="premium-refund-{id}"[^>]*>""").Value;
            Assert.Contains("aria-invalid=\"true\"", element);
            Assert.Contains("aria-describedby=", element);
        }
        Assert.Matches("""<button[^>]*>period: """, html);

        var corrected = await Render(new PremiumRefund { Enabled = true });
        Assert.DoesNotContain("aria-invalid=\"true\"", corrected);
        Assert.DoesNotContain("period: Must be one of", corrected);
    }

    [Fact]
    public void OptionsMatchSourceValuesAndOrder()
    {
        Assert.Equal(
            ["GLA", "LSDB", "CI", "GIP", "FC", "TIP"],
            PremiumRefundOptions.ProProducts);
        Assert.Equal(
            [
                "Gross Premium",
                "Gross Premium Less CO and Cost of PRO"
            ],
            PremiumRefundOptions.PremiumDefinitions);
        Assert.Equal(["Yes", "No"], PremiumRefundOptions.YesNo);
    }

    [Fact]
    public void NewPremiumRefundUsesSourceDefaults()
    {
        var premiumRefund = new PremiumRefund();

        Assert.False(premiumRefund.Enabled);
        Assert.Equal(3, premiumRefund.Period);
        Assert.Equal("Gross Premium", premiumRefund.PremiumDefinition);
        Assert.Equal(0.5m, premiumRefund.SharePct);
        Assert.Equal(0.85m, premiumRefund.PctOfPremium);
        Assert.Equal("Yes", premiumRefund.LossesCarriedForward);
        Assert.Equal(0.03m, premiumRefund.ProLoading);
        Assert.Equal(6, premiumRefund.Applies.Count);
        Assert.Equal(
            PremiumRefundOptions.ProProducts,
            premiumRefund.Applies.Keys);
        Assert.All(premiumRefund.Applies.Values, Assert.False);
    }

    [Fact]
    public void AppliesToUsesExactKeysAndDefaultsMissingKeysToFalse()
    {
        var premiumRefund = new PremiumRefund();
        premiumRefund.Applies["GLA"] = true;

        Assert.True(premiumRefund.AppliesTo("GLA"));
        Assert.False(premiumRefund.AppliesTo("LSDB"));
        Assert.False(premiumRefund.AppliesTo("gla"));
        Assert.False(premiumRefund.AppliesTo("missing"));
        Assert.False(premiumRefund.AppliesTo(null));
        premiumRefund.Applies["custom"] = false;
        Assert.False(premiumRefund.AppliesTo("custom"));
    }

    [Fact]
    public void InstancesHaveIndependentApplicabilityMaps()
    {
        var first = new PremiumRefund();
        var second = new PremiumRefund();

        first.Applies["GLA"] = true;
        first.Applies.Remove("TIP");

        Assert.NotSame(first.Applies, second.Applies);
        Assert.True(first.AppliesTo("GLA"));
        Assert.False(second.AppliesTo("GLA"));
        Assert.Contains("TIP", second.Applies.Keys);
    }
}
