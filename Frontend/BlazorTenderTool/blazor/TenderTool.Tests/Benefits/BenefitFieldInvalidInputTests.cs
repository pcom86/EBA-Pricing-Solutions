#nullable enable

using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application;
using TenderTool.Application.Benefits;
using TenderTool.Domain.Categories;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.Products;
using TenderTool.Tests.Progress;
using TenderTool.Web.Components.Benefits;

namespace TenderTool.Tests.Benefits;

public sealed class BenefitFieldInvalidInputTests
{
    [Theory]
    [InlineData("not-a-number")]
    [InlineData("1e100")]
    [InlineData("Infinity")]
    public async Task InvalidNumericDraftIsRejectedWithoutClearingStoredValue(string draft)
    {
        var references = await LocalProductReferenceTests.LoadRealAsync();
        using var provider = new ServiceCollection()
            .AddLocalProducts(references)
            .BuildServiceProvider();
        var products = provider.GetRequiredService<ProductRegistry>();
        var state = new AppState(products);
        var editor = new BenefitFieldEditor(state, products);
        var category = state.AddCategory("Synthetic category")!;
        state.ActiveQuote.SetAllocated("Accidental Death", category.Id, true);
        var benefit = Assert.IsType<AccidentalDeathCategory>(
            state.ActiveQuote.Benefit("Accidental Death", category.Id));
        benefit.BenefitMultiple = 3.5m;
        var field = Assert.Single(
            editor.GetFields(category.Id),
            item => item.Field.Key == "benefit_multiple").Field;
        var editSucceeded = true;
        Func<Task>? pendingCommit = null;
        var component = new BenefitField();
        ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(BenefitField.Field)] = field,
            [nameof(BenefitField.Value)] = ProductFieldValue.FromNumber(3.5m),
            [nameof(BenefitField.Changed)] = EventCallback.Factory.Create<ProductFieldValue?>(
                this,
                value =>
                {
                    editSucceeded = editor.TryEdit(category.Id, field.Key, value).Succeeded;
                }),
            [nameof(BenefitField.CommitPendingChanged)] = EventCallback.Factory.Create<Func<Task>?>(
                this,
                commit => pendingCommit = commit)
        }).SetParameterProperties(component);

        await InvokeBenefitFieldMethodAsync(
            component,
            "TrackNumberDraftAsync",
            new ChangeEventArgs { Value = draft });
        Assert.NotNull(pendingCommit);
        await pendingCommit!();

        Assert.False(editSucceeded);
        Assert.Equal(3.5m, benefit.BenefitMultiple);
    }

    private static Task InvokeBenefitFieldMethodAsync(
        BenefitField component,
        string methodName,
        params object?[] arguments) =>
        (Task)typeof(BenefitField).GetMethod(
            methodName,
            BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(component, arguments)!;
}
