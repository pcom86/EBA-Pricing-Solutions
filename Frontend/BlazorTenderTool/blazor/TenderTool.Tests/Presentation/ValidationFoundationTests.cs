#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TenderTool.Domain.Validation;
using TenderTool.Domain.Schemes;
using TenderTool.Web.Components.Validation;
using TenderTool.Web.Validation;

namespace TenderTool.Tests.Presentation;

public sealed class ValidationFoundationTests
{
    [Fact]
    public void SchemePresentationLeavesUnknownIssuesWithoutInventingTargets()
    {
        var known = new ValidationIssue("inputs", nameof(SchemeDetails.Doer), -1, "Required");
        var unknown = new ValidationIssue("inputs", "unknown", -1, "Summary only");
        Assert.Equal(new ValidationTarget("scheme", nameof(SchemeDetails.Doer)),
            Assert.Single(SchemeValidationPresentation.Present(known).Targets));
        Assert.Empty(SchemeValidationPresentation.Present(unknown).Targets);
    }

    [Fact]
    public void StateScopesAndDeduplicatesMessages()
    {
        var target = new ValidationTarget("synthetic", "nested.items.2.field", "item-7");
        var issue = new ValidationIssue("synthetic", "field", 2, "Required") { Targets = [target] };
        var state = new ValidationState();
        state.Replace("quote-a", [issue, issue]);
        state.Replace("quote-b", [issue with { Message = "Other quote" }]);
        Assert.Equal("Required", Assert.Single(state.For("quote-a", target)).Message);
        state.Replace("quote-a", []);
        Assert.Empty(state.For("quote-a", target));
        Assert.Equal("Other quote", Assert.Single(state.For("quote-b", target)).Message);
    }

    [Theory]
    [InlineData("input", "text")]
    [InlineData("input", "number")]
    [InlineData("input", "checkbox")]
    [InlineData("input", "radio")]
    [InlineData("input", "date")]
    [InlineData("select", null)]
    [InlineData("textarea", null)]
    public async Task SyntheticFieldRendersAccessibleErrorsAndClearsAfterRevalidation(string element, string? type)
    {
        using var services = new ServiceCollection().AddLogging().AddScoped<ValidationState>().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var target = new ValidationTarget("synthetic", "nested.new_field", "item-7");
        var issue = new ValidationIssue("synthetic", "new_field", -1, "Required") { Targets = [target] };
        var state = services.GetRequiredService<ValidationState>();
        state.Replace("synthetic-form", [issue]);
        RenderFragment<ValidationFieldContext> content = context => builder =>
        {
            builder.OpenElement(0, element);
            builder.AddMultipleAttributes(1, context.Attributes("form-control"));
            if (type is not null) builder.AddAttribute(2, "type", type);
            builder.CloseElement();
        };
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var rendered = await renderer.RenderComponentAsync<ValidationField>(ParameterView.FromDictionary(
                new Dictionary<string, object?>
                {
                    [nameof(ValidationField.Target)] = target,
                    [nameof(ValidationField.Scope)] = "synthetic-form",
                    [nameof(ValidationField.ChildContent)] = content
                }));
            var html = rendered.ToHtmlString();
            Assert.Contains("form-control tt-invalid", html);
            Assert.Contains("aria-invalid=\"true\"", html);
            Assert.Contains("aria-describedby=", html);
            Assert.Contains("Required", html);
            Assert.Contains("data-validation-path=\"nested.new_field\"", html);
            state.Replace("synthetic-form", []);
            html = rendered.ToHtmlString();
            Assert.DoesNotContain("aria-invalid", html);
            Assert.DoesNotContain("Required", html);
        });
    }
}
