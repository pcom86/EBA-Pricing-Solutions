#nullable enable

using Microsoft.AspNetCore.Components;

namespace TenderTool.Web.Components.Members;

internal sealed class MemberInputEvents : IHandleEvent
{
    public EventCallback<ChangeEventArgs> Stage(Func<ChangeEventArgs, Task> callback) =>
        EventCallback.Factory.Create(this, callback);

    Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem callback, object? argument) =>
        callback.InvokeAsync(argument);
}
