#nullable enable

using Microsoft.Extensions.DependencyInjection;
using TenderTool.Web.Navigation;

namespace TenderTool.Tests.Navigation;

public sealed class EditorNavigationBoundaryTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BoundaryBlocksDeniedLinkAndHistoryNavigation(bool isIntercepted)
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        using var registration = fixture.Services.GetRequiredService<EditorNavigationGuard>()
            .Register(() => Task.FromResult(false));

        Assert.False(await fixture.NavigateAsync("setup", isIntercepted));
        Assert.Equal("http://localhost/", fixture.Navigation.Uri);
    }

    [Fact]
    public async Task NavigationCompletesWhenTheActiveEditorAllowsIt()
    {
        await using var fixture = await EditorNavigationFixture.CreateAsync();
        using var registration = fixture.Services.GetRequiredService<EditorNavigationGuard>()
            .Register(() => Task.FromResult(true));

        Assert.True(await fixture.NavigateAsync("setup"));
        Assert.Equal("http://localhost/setup", fixture.Navigation.Uri);
    }
}
