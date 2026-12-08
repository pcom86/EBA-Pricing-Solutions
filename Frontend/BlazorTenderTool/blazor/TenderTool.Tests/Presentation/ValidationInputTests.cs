#nullable enable

using System.Linq.Expressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TenderTool.Domain.Schemes;
using TenderTool.Web.Components.Validation;

namespace TenderTool.Tests.Presentation;

public sealed class ValidationInputTests
{
    [Theory]
    [InlineData(typeof(ValidationInputText))]
    [InlineData(typeof(ValidationInputDate<DateOnly?>))]
    [InlineData(typeof(ValidationInputSelect<int>))]
    public async Task PresentationErrorsSurviveEditContextWithoutParsingErrors(Type inputType)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var details = new SchemeDetails();
        var editContext = new EditContext(details);
        object expression = inputType == typeof(ValidationInputText)
            ? (Expression<Func<string?>>)(() => details.SchemeName)
            : inputType == typeof(ValidationInputDate<DateOnly?>)
                ? (Expression<Func<DateOnly?>>)(() => details.CommencementDate)
                : (Expression<Func<int>>)(() => details.QuoteNumber);
        RenderFragment content = builder =>
        {
            builder.OpenComponent(0, inputType);
            builder.AddAttribute(1, "ValueExpression", expression);
            builder.AddAttribute(2, "HasPresentationError", true);
            builder.AddAttribute(3, "aria-invalid", "true");
            builder.CloseComponent();
        };
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var rendered = await renderer.RenderComponentAsync<CascadingValue<EditContext>>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    ["Value"] = editContext,
                    ["ChildContent"] = content
                }));
            Assert.Contains("aria-invalid=\"true\"", rendered.ToHtmlString());
        });
    }
}
