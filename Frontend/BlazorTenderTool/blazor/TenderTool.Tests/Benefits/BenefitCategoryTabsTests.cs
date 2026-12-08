#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TenderTool.Domain.Categories;
using TenderTool.Web.Components.Benefits;

namespace TenderTool.Tests.Benefits;

public sealed class BenefitCategoryTabsTests
{
    [Fact]
    public async Task RendersAllocatedCategoriesAndMarksTheSelectedCategory()
    {
        var categories = new CategorySet();
        var selected = categories.Add("First")!;
        categories.Add("Second");

        var html = await RenderAsync(categories.Items, selected.Id.Value);

        Assert.Contains("First", html);
        Assert.Contains("Second", html);
        Assert.Contains("aria-pressed=\"true\"", html);
        Assert.Contains("aria-pressed=\"false\"", html);
    }

    [Fact]
    public async Task DisabledStatePreventsCategorySelection()
    {
        var categories = new CategorySet();
        var selected = categories.Add("First")!;

        var html = await RenderAsync(categories.Items, selected.Id.Value, disabled: true);

        Assert.Contains("disabled", html);
    }

    private static async Task<string> RenderAsync(
        IReadOnlyList<Category> categories,
        int selectedCategoryCode,
        bool disabled = false)
    {
        using var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(
            services,
            services.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var result = await renderer.RenderComponentAsync<BenefitCategoryTabs>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(BenefitCategoryTabs.Categories)] = categories,
                    [nameof(BenefitCategoryTabs.SelectedCategoryCode)] = selectedCategoryCode,
                    [nameof(BenefitCategoryTabs.Disabled)] = disabled,
                    [nameof(BenefitCategoryTabs.SelectionChanged)] =
                        EventCallback.Factory.Create<ChangeEventArgs>(
                            new object(),
                            _ => Task.CompletedTask)
                }));
            return result.ToHtmlString();
        });
    }
}
