#nullable enable

using TenderTool.Web.Navigation;

namespace TenderTool.Web.Components.Pages;

public partial class Members
{
    protected override void OnInitialized() =>
        _guardRegistration = NavigationGuard.Register(PrepareToLeaveAsync);

    private Task<bool> PrepareToLeaveAsync() => InputCommitter.PrepareToLeaveAsync(
        InvokeAsync, () => _operation, CanLeave,
        () => _grid?.CommitPendingAsync() ?? Task.CompletedTask);

    private bool CanLeave() =>
        !_stop.IsCancellationRequested && !_saveFailed && !_busy && _error is null
        && !_cleanupOpen && !_confirmClear && !_copyOpen && !_bookCopyOpen && !_ageBenefitOpen;
}
