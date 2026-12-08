#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Members;
using TenderTool.Domain.Rules;
using MembersPage = TenderTool.Web.Components.Pages.Members;
using MemberSheetGrid = TenderTool.Web.Components.Members.MemberSheetGrid;

namespace TenderTool.Tests.Navigation;

public sealed class MembersNavigationGuardTests
{
    [Fact]
    public async Task HistoryNavigationCommitsAndPersistsTheStagedMemberCell()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        var persistence = AutosaveEditPayloadTests.Capture(fixture);
        var editor = fixture.Services.GetRequiredService<MemberSheetEditor>();
        editor.AddRow(MemberData.MasterSheet);
        await fixture.RenderAsync<MembersPage>();
        var grid = fixture.Component<MemberSheetGrid>();
        var column = editor.Columns(MemberData.MasterSheet).ToList()
            .FindIndex(item => item.Field == "name");
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(grid, "StageInputAsync",
            Assert.Single(editor.Rows(MemberData.MasterSheet)), column, new ChangeEventArgs { Value = "Pending member name" }));

        Assert.Equal(string.Empty, Assert.Single(editor.Rows(MemberData.MasterSheet)).Name);
        Assert.True(await fixture.NavigateAsync("quotes", isIntercepted: false));

        Assert.Equal("Pending member name", Assert.Single(editor.Rows(MemberData.MasterSheet)).Name);
        Assert.Equal(1, fixture.Repository.Writes);
        Assert.Equal("Pending member name",
            Assert.Single((await AutosaveEditPayloadTests.ReadSnapshot(fixture, persistence))
                .ActiveQuote.Members.GetSheetRows(MemberData.MasterSheet)).Name);
    }

    [Fact]
    public async Task FailedSaveOfStagedMemberCellBlocksHistoryNavigation()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        var editor = fixture.Services.GetRequiredService<MemberSheetEditor>();
        editor.AddRow(MemberData.MasterSheet);
        await fixture.RenderAsync<MembersPage>();
        var grid = fixture.Component<MemberSheetGrid>();
        var column = editor.Columns(MemberData.MasterSheet).ToList()
            .FindIndex(item => item.Field == "name");
        fixture.Repository.Fail = true;
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(grid, "StageInputAsync",
            Assert.Single(editor.Rows(MemberData.MasterSheet)), column, new ChangeEventArgs { Value = "Pending member name" }));

        Assert.False(await fixture.NavigateAsync("quotes", isIntercepted: false));

        Assert.Equal("http://localhost/", fixture.Navigation.Uri);
        Assert.Equal("Pending member name", Assert.Single(editor.Rows(MemberData.MasterSheet)).Name);
        Assert.Equal(1, fixture.Repository.Writes);
    }

    [Fact]
    public async Task RouteNavigationCommitsMemberEditAndBlocksAfterFailedSave()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        var editor = fixture.Services.GetRequiredService<MemberSheetEditor>();
        editor.AddRow(MemberData.MasterSheet);
        await fixture.RenderAsync<MembersPage>();
        var grid = fixture.Component<MemberSheetGrid>();
        var column = editor.Columns(MemberData.MasterSheet).ToList()
            .FindIndex(item => item.Field == "name");
        fixture.JavaScript.OnFlush = () => EditorNavigationFixture.Call(grid, "EditAsync",
            0, column, new ChangeEventArgs { Value = "Synthetic" });

        Assert.True(await fixture.NavigateAsync("quotes"));
        Assert.Equal("Synthetic", Assert.Single(editor.Rows(MemberData.MasterSheet)).Name);
        Assert.Equal(1, fixture.Repository.Writes);

        fixture.Repository.Fail = true;
        fixture.JavaScript.OnFlush = () => EditorNavigationFixture.Call(grid, "EditAsync",
            0, column, new ChangeEventArgs { Value = "Changed" });

        Assert.False(await fixture.NavigateAsync("members"));
        Assert.Equal("http://localhost/quotes", fixture.Navigation.Uri);
        Assert.Equal("Changed", Assert.Single(editor.Rows(MemberData.MasterSheet)).Name);
        Assert.Equal(2, fixture.Repository.Writes);
    }

    [Fact]
    public async Task NavigationWaitsForAnActiveMemberSaveAndThenCommitsFocusedEdit()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        var editor = fixture.Services.GetRequiredService<MemberSheetEditor>();
        editor.AddRow(MemberData.MasterSheet);
        await fixture.RenderAsync<MembersPage>();
        var grid = fixture.Component<MemberSheetGrid>();
        var column = editor.Columns(MemberData.MasterSheet).ToList()
            .FindIndex(item => item.Field == "name");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Repository.BeforeSave = async () =>
        {
            if (fixture.Repository.Writes != 1) return;
            started.SetResult();
            await finish.Task;
        };
        var firstEdit = fixture.DispatchAsync(() => EditorNavigationFixture.Call(grid, "EditAsync",
            0, column, new ChangeEventArgs { Value = "First" }));
        await started.Task;
        fixture.JavaScript.OnFlush = () => EditorNavigationFixture.Call(grid, "EditAsync",
            0, column, new ChangeEventArgs { Value = "Second" });

        var navigation = fixture.NavigateAsync("quotes");
        await fixture.DispatchAsync(() => Task.CompletedTask);
        var waitedForSave = fixture.JavaScript.OnFlush is not null;
        finish.SetResult();
        await firstEdit;

        Assert.True(await navigation);
        Assert.True(waitedForSave);
        Assert.Equal("Second", Assert.Single(editor.Rows(MemberData.MasterSheet)).Name);
        Assert.Equal(2, fixture.Repository.Writes);
    }

    [Fact]
    public async Task NavigationIsBlockedAfterAMemberOperationFails()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        await fixture.RenderAsync<MembersPage>();
        var page = fixture.Component<MembersPage>();
        await fixture.DispatchAsync(() => EditorNavigationFixture.Call(page, "RunAsync",
            (Func<Task>)(() => Task.FromException(new InvalidOperationException("Synthetic failure")))));

        Assert.False(await fixture.NavigateAsync("quotes"));
        Assert.Equal("http://localhost/", fixture.Navigation.Uri);
        Assert.Equal(0, fixture.Repository.Writes);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task FocusedEditControlsQuoteSwitch(bool failSave, int expectedActiveIndex)
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        fixture.State.AddQuote();
        fixture.State.SetActive(0);
        var editor = fixture.Services.GetRequiredService<MemberSheetEditor>();
        editor.AddRow(MemberData.MasterSheet);
        var sourceRows = editor.Rows(MemberData.MasterSheet);
        await fixture.RenderAsync<MembersPage>();
        var grid = fixture.Component<MemberSheetGrid>();
        var column = editor.Columns(MemberData.MasterSheet).ToList()
            .FindIndex(item => item.Field == "name");
        fixture.Repository.Fail = failSave;
        fixture.JavaScript.OnFlush = () => EditorNavigationFixture.Call(grid, "EditAsync",
            0, column, new ChangeEventArgs { Value = "Synthetic" });

        await EditorNavigationFixture.Call(fixture.Component<MembersPage>(), "SwitchQuoteAsync", 1);

        Assert.Equal(expectedActiveIndex, fixture.State.ActiveIndex);
        Assert.Equal("Synthetic", Assert.Single(sourceRows).Name);
        Assert.Equal(failSave ? 1 : 2, fixture.Repository.Writes);
    }
}
