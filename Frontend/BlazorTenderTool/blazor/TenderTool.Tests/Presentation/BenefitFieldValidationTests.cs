#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TenderTool.Domain.Products;
using TenderTool.Domain.Validation;
using TenderTool.Web.Components.Benefits;
using TenderTool.Web.Validation;

namespace TenderTool.Tests.Presentation;

public sealed class BenefitFieldValidationTests
{
    [Theory]
    [InlineData("bool", false, false)]
    [InlineData("num", false, false)]
    [InlineData("num", true, false)]
    [InlineData("num", true, true)]
    [InlineData("text", true, false)]
    public async Task SupportedControlsExposeAccessibleValidation(string kind, bool hasChoices, bool editable)
    {
        using var services = new ServiceCollection().AddLogging().AddScoped<ValidationState>().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var field = new FieldSpec("synthetic_field", "Synthetic field", "Details", kind,
            hasChoices ? ["1", "2"] : null, editable: editable);
        var issue = new ValidationIssue("GLA", field.Key, 0, "Invalid value");

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var rendered = await renderer.RenderComponentAsync<BenefitField>(ParameterView.FromDictionary(
                new Dictionary<string, object?>
                {
                    [nameof(BenefitField.Field)] = field,
                    [nameof(BenefitField.Issues)] = new[] { issue }
                }));
            var html = rendered.ToHtmlString();
            Assert.Contains("tt-invalid", html);
            Assert.Contains("aria-invalid=\"true\"", html);
            Assert.Contains("aria-describedby=", html);
            Assert.Contains("Invalid value", html);
        });
    }
}
