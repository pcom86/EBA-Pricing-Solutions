#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Domain.Categories;
using TenderTool.Web.Components.Pages;
using PremiumRefundEditor = TenderTool.Web.Components.Pages.PremiumRefundEditor;

namespace TenderTool.Tests.Navigation;

public sealed class SetupNavigationGuardTests
{
    [Fact]
    public async Task HistoryNavigationCommitsPendingCategoryNameAndPersistsIt()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        var persistence = AutosaveEditPayloadTests.Capture(fixture);
        fixture.State.SetCategoryCount(1);
        await fixture.RenderAsync<Setup>();
        var page = fixture.Component<Setup>();
        var category = Assert.Single(fixture.State.Categories.Items);
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "StageCategoryNameAsync",
            category.Id.Value, new ChangeEventArgs { Value = "Pending category name" }));

        Assert.NotEqual("Pending category name", category.Name);
        Assert.True(await fixture.NavigateAsync("quotes", isIntercepted: false));

        Assert.Equal("Pending category name", Assert.Single(fixture.State.Categories.Items).Name);
        Assert.Equal(1, fixture.Repository.Writes);
        Assert.Equal("Pending category name",
            Assert.Single((await AutosaveEditPayloadTests.ReadSnapshot(fixture, persistence)).Categories.Items).Name);
    }

    [Fact]
    public async Task InvalidPendingCategoryCountBlocksHistoryNavigation()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        await fixture.RenderAsync<Setup>();
        var page = fixture.Component<Setup>();
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "StageCategoryCountAsync",
            new ChangeEventArgs { Value = "1.5" }));

        Assert.False(await fixture.NavigateAsync("benefits/gla", isIntercepted: false));

        Assert.Equal("http://localhost/", fixture.Navigation.Uri);
        Assert.Equal(0, fixture.Repository.Writes);
        Assert.Contains("whole number", (string)typeof(Setup)
            .GetField("_error", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(page)!);
    }

    [Fact]
    public async Task FailedSaveOfPendingCategoryNameBlocksHistoryNavigation()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        fixture.State.SetCategoryCount(1);
        await fixture.RenderAsync<Setup>();
        var page = fixture.Component<Setup>();
        var category = Assert.Single(fixture.State.Categories.Items);
        fixture.Repository.Fail = true;
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "StageCategoryNameAsync",
            category.Id.Value, new ChangeEventArgs { Value = "Pending category name" }));

        Assert.False(await fixture.NavigateAsync("quotes", isIntercepted: false));

        Assert.Equal("http://localhost/", fixture.Navigation.Uri);
        Assert.Equal("Pending category name", category.Name);
        Assert.Equal(1, fixture.Repository.Writes);
    }

    [Fact]
    public async Task InvalidPendingBrowserInputPreventsRouteTransition()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        await fixture.RenderAsync<Setup>();
        fixture.JavaScript.InvalidInput = true;

        Assert.False(await fixture.NavigateAsync("benefits/gla"));
        Assert.Equal("http://localhost/", fixture.Navigation.Uri);
        Assert.Equal(0, fixture.Repository.Writes);
    }

    [Fact]
    public async Task PremiumRefundEditIsSavedBeforeLeavingAndSaveFailureBlocks()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        await fixture.RenderAsync<Setup>();
        var editor = fixture.Component<PremiumRefundEditor>();
        fixture.JavaScript.OnFlush = () => EditorNavigationFixture.Call(editor, "ChangeEnabledAsync",
            new ChangeEventArgs { Value = true });

        Assert.True(await fixture.NavigateAsync("benefits/gla"));
        Assert.True(fixture.State.ActiveQuote.PremiumRefund.Enabled);
        Assert.Equal(1, fixture.Repository.Writes);

        fixture.Repository.Fail = true;
        fixture.JavaScript.OnFlush = () => EditorNavigationFixture.Call(editor, "ChangeEnabledAsync",
            new ChangeEventArgs { Value = false });

        Assert.False(await fixture.NavigateAsync("benefits/gla"));
        Assert.Equal("http://localhost/benefits/gla", fixture.Navigation.Uri);
        Assert.Equal(2, fixture.Repository.Writes);
    }

    [Fact]
    public async Task SetupCommitsPendingAllocationBeforeBenefitNavigation()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        await fixture.RenderAsync<Setup>();
        var page = fixture.Component<Setup>();
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "ChangeCategoryCountAsync",
            new ChangeEventArgs { Value = "1" }));
        var category = Assert.Single(fixture.State.Categories.Items);
        fixture.JavaScript.OnFlush = () => EditorNavigationFixture.Call(page, "SetAllocationAsync",
            "GLA", category.Id, new ChangeEventArgs { Value = true });

        Assert.True(await fixture.NavigateAsync("benefits/gla"));
        Assert.True(fixture.State.ActiveQuote.IsAllocated("GLA", category.Id));
        Assert.Equal(2, fixture.Repository.Writes);
    }

    [Fact]
    public async Task FailedQuoteSwitchDoesNotChangeTheActiveQuote()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        fixture.State.AddQuote();
        fixture.State.SetActive(0);
        await fixture.RenderAsync<Setup>();
        fixture.Repository.Fail = true;
        fixture.JavaScript.OnFlush = () => EditorNavigationFixture.Call(
            fixture.Component<Setup>(), "ChangeCategoryCountAsync",
            new ChangeEventArgs { Value = "1" });

        await EditorNavigationFixture.Call(fixture.Component<Setup>(), "SwitchQuoteAsync", 1);

        Assert.Equal(0, fixture.State.ActiveIndex);
        Assert.Equal(1, fixture.Repository.Writes);
    }
}
