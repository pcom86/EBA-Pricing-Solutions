#nullable enable

using Microsoft.AspNetCore.Components;

namespace TenderTool.Tests.Navigation;

internal sealed class TestNavigationManager : NavigationManager
{
    public TestNavigationManager() => Initialize("http://localhost/", "http://localhost/");

    public bool IsNavigationLocked { get; private set; }

    public async Task<bool> TryNavigateAsync(string target, bool isIntercepted)
    {
        var absoluteTarget = ToAbsoluteUri(target).AbsoluteUri;
        var allowed = await NotifyLocationChangingAsync(absoluteTarget, null, isIntercepted);
        if (allowed)
        {
            Uri = absoluteTarget;
            NotifyLocationChanged(isIntercepted);
        }

        return allowed;
    }

    protected override void NavigateToCore(string uri, bool forceLoad) =>
        throw new NotSupportedException("Use TryNavigateAsync to exercise location-changing handlers.");

    protected override void SetNavigationLockState(bool value) => IsNavigationLocked = value;
}
