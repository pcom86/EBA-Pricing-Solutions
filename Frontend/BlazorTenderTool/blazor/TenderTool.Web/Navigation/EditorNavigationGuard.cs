#nullable enable

namespace TenderTool.Web.Navigation;

public sealed class EditorNavigationGuard(ILogger<EditorNavigationGuard> logger)
{
    private readonly object _sync = new();
    private Registration? _active;

    public IDisposable Register(Func<Task<bool>> canLeave)
    {
        ArgumentNullException.ThrowIfNull(canLeave);
        var registration = new Registration(this, canLeave);
        lock (_sync)
        {
            _active = registration;
        }
        return registration;
    }

    public Task<bool> CanLeaveAsync()
    {
        Registration owner;
        TaskCompletionSource<bool> completion;
        lock (_sync)
        {
            if (_active is null) return Task.FromResult(true);
            owner = _active;
            if (owner.Pending is { } pending) return pending;
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            owner.Pending = completion.Task;
        }

        _ = InvokeAsync(owner, completion);
        return completion.Task;
    }

    private async Task InvokeAsync(Registration owner, TaskCompletionSource<bool> completion)
    {
        var allowed = false;
        try
        {
            Func<Task<bool>>? canLeave;
            lock (_sync) canLeave = ReferenceEquals(_active, owner) ? owner.CanLeave : null;
            if (canLeave is not null) allowed = await canLeave();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The active editor navigation guard failed.");
        }
        lock (_sync)
        {
            allowed &= ReferenceEquals(_active, owner);
            owner.Pending = null;
            completion.TrySetResult(allowed);
        }
    }

    private void Unregister(Registration registration)
    {
        lock (_sync)
        {
            if (ReferenceEquals(_active, registration)) _active = null;
            registration.CanLeave = null;
        }
    }

    private sealed class Registration(EditorNavigationGuard owner, Func<Task<bool>> canLeave) : IDisposable
    {
        public Func<Task<bool>>? CanLeave { get; set; } = canLeave;
        public Task<bool>? Pending { get; set; }

        public void Dispose() => owner.Unregister(this);
    }
}
