#nullable enable

using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Schemes.Editing;
using TenderTool.Web.Components.Pages;

namespace TenderTool.Tests.Navigation;

public sealed class SchemeNavigationGuardTests
{
    [Fact]
    public async Task HistoryNavigationSavesTheLatestSchemeDraft()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        var persistence = AutosaveEditPayloadTests.Capture(fixture);
        await fixture.RenderAsync<Scheme>();
        var page = fixture.Component<Scheme>();
        var draft = await fixture.Services.GetRequiredService<SchemeEditor>().LoadAsync();
        EditorNavigationFixture.Set(page, "_draft", draft);
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "UpdateDetailsDraftAsync",
            draft.Value.Details with { SchemeName = "Pending Scheme name" }));

        Assert.Equal("Pending Scheme name", fixture.State.ActiveQuote.Scheme.Details.SchemeName);
        Assert.Equal(0, fixture.Repository.Writes);
        Assert.True(await fixture.NavigateAsync("quotes", isIntercepted: false));

        Assert.Equal("Pending Scheme name", fixture.State.ActiveQuote.Scheme.Details.SchemeName);
        Assert.Equal(1, fixture.Repository.Writes);
        Assert.Equal("Pending Scheme name",
            (await AutosaveEditPayloadTests.ReadSnapshot(fixture, persistence)).Scheme.Details.SchemeName);
    }

    [Fact]
    public async Task FailedSaveOfLatestSchemeDraftBlocksHistoryNavigation()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        await fixture.RenderAsync<Scheme>();
        var page = fixture.Component<Scheme>();
        var draft = await fixture.Services.GetRequiredService<SchemeEditor>().LoadAsync();
        EditorNavigationFixture.Set(page, "_draft", draft);
        fixture.Repository.Fail = true;
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "UpdateDetailsDraftAsync",
            draft.Value.Details with { SchemeName = "Pending Scheme name" }));

        Assert.False(await fixture.NavigateAsync("quotes", isIntercepted: false));

        Assert.Equal("http://localhost/", fixture.Navigation.Uri);
        Assert.Equal("Pending Scheme name", fixture.State.ActiveQuote.Scheme.Details.SchemeName);
        Assert.Equal(1, fixture.Repository.Writes);
    }

    [Fact]
    public async Task RouteNavigationIsBlockedForInvalidInputOrFailedSave()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        await fixture.RenderAsync<Scheme>();
        var page = fixture.Component<Scheme>();
        var draft = await fixture.Services.GetRequiredService<SchemeEditor>().LoadAsync();
        EditorNavigationFixture.Set(page, "_draft", draft);
        var context = new EditContext(draft.Value);
        var messages = new ValidationMessageStore(context);
        messages.Add(new FieldIdentifier(draft.Value, "Fees"), "Invalid input");
        var form = new EditForm();
        typeof(EditForm).GetProperty(nameof(EditForm.EditContext))!.SetValue(form, context);
        EditorNavigationFixture.Set(page, "_form", form);

        Assert.False(await fixture.NavigateAsync("setup"));
        Assert.Equal("http://localhost/", fixture.Navigation.Uri);
        Assert.Equal(0, fixture.Repository.Writes);

        messages.Clear();
        EditorNavigationFixture.Set(page, "_error", null!);
        fixture.Repository.Fail = true;
        fixture.JavaScript.OnFlush = () => EditorNavigationFixture.Call(page, "ChangeDetailsAsync",
            draft.Value.Details with { SchemeName = "Synthetic" });

        Assert.False(await fixture.NavigateAsync("setup"));
        Assert.Equal("http://localhost/", fixture.Navigation.Uri);
        Assert.Equal(1, fixture.Repository.Writes);
    }

    [Fact]
    public async Task RouteNavigationCommitsAndPersistsTheFocusedSchemeField()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        await fixture.RenderAsync<Scheme>();
        var draft = await fixture.Services.GetRequiredService<SchemeEditor>().LoadAsync();
        var page = fixture.Component<Scheme>();
        EditorNavigationFixture.Set(page, "_draft", draft);
        fixture.JavaScript.OnFlush = () => EditorNavigationFixture.Call(page, "ChangeDetailsAsync",
            draft.Value.Details with { SchemeName = "Synthetic" });

        Assert.True(await fixture.NavigateAsync("setup"));
        Assert.Equal("http://localhost/setup", fixture.Navigation.Uri);
        Assert.Equal(1, fixture.Repository.Writes);
    }

    [Fact]
    public async Task QuoteSwitchCommitsTheFocusedSchemeFieldBeforeChangingQuote()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        fixture.State.AddQuote();
        fixture.State.SetActive(0);
        await fixture.RenderAsync<Scheme>();
        var page = fixture.Component<Scheme>();
        var draft = await fixture.Services.GetRequiredService<SchemeEditor>().LoadAsync();
        EditorNavigationFixture.Set(page, "_draft", draft);
        fixture.JavaScript.OnFlush = () => EditorNavigationFixture.Call(page, "ChangeDetailsAsync",
            draft.Value.Details with { SchemeName = "Synthetic" });

        await EditorNavigationFixture.Call(page, "SwitchAsync", 1);

        Assert.Equal(1, fixture.State.ActiveIndex);
        Assert.Equal(2, fixture.Repository.Writes);
    }
}
