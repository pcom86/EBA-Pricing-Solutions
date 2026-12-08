#nullable enable

using Microsoft.JSInterop;

namespace TenderTool.Web.Navigation;

public sealed class EditorInputCommitter(
    IJSRuntime javaScript, ILogger<EditorInputCommitter> logger)
{
    public async Task<bool> PrepareToLeaveAsync(
        Func<Func<Task>, Task> dispatch,
        Func<Task?> activeOperation,
        Func<bool> canLeave,
        Func<Task> commitPending)
    {
        var allowed = false;
        await dispatch(async () =>
        {
            if (activeOperation() is { } pending) await pending;
            if (!canLeave()) return;
            if (!await FlushAsync()) return;
            if (activeOperation() is { } operation) await operation;
            if (!canLeave()) return;
            await commitPending();
            if (activeOperation() is { } commit) await commit;
            allowed = canLeave();
        });
        return allowed;
    }

    public async Task<bool> FlushAsync()
    {
        await using var module = await javaScript.InvokeAsync<IJSObjectReference>(
            "import", "./js/editorNavigationGuard.js");
        var committed = await module.InvokeAsync<bool>("flushActiveEdit");
        if (!committed) logger.LogWarning("Invalid browser input prevented editor navigation.");
        return committed;
    }
}
