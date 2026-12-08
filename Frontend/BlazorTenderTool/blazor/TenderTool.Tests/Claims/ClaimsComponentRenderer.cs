#nullable enable
#pragma warning disable BL0006

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;

namespace TenderTool.Tests.Claims;

internal sealed class ClaimsComponentRenderer(IServiceProvider services, ILoggerFactory loggerFactory)
    : Renderer(services, loggerFactory)
{
    public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

    public int Attach<T>() where T : IComponent => AssignRootComponentId(InstantiateComponent(typeof(T)));

    public Task RenderAsync(int id, ParameterView parameters) => RenderRootComponentAsync(id, parameters);

    public Task ClickAsync(int id, string label) =>
        DispatchEventAsync(ButtonHandler(id, label), null, new MouseEventArgs());

    public Task ChangeSelectAsync(int id, string value) =>
        DispatchEventAsync(FirstHandler(id, "select", "onchange"), null, new ChangeEventArgs { Value = value });

    public Task ChangeInputAsync(int id, string label, int occurrence, string value) =>
        DispatchEventAsync(InputHandler(id, label, occurrence), null, new ChangeEventArgs { Value = value });

    public IReadOnlyList<string> Text(int id) => Frames(id)
        .Where(frame => frame.FrameType == RenderTreeFrameType.Text)
        .Select(frame => frame.TextContent).ToArray();

    protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

    protected override void HandleException(Exception exception) => throw exception;

    private ulong ButtonHandler(int id, string label)
    {
        var frames = Frames(id);
        for (var index = 0; index < frames.Length; index++)
        {
            if (frames[index].FrameType != RenderTreeFrameType.Element || frames[index].ElementName != "button")
                continue;
            var end = index + frames[index].ElementSubtreeLength;
            var text = string.Concat(frames[(index + 1)..end]
                .Where(frame => frame.FrameType == RenderTreeFrameType.Text)
                .Select(frame => frame.TextContent));
            if (text.Trim() == label) return Handler(frames, index, end, "onclick");
        }
        throw new InvalidOperationException($"Button '{label}' was not rendered.");
    }

    private ulong FirstHandler(int id, string element, string attribute)
    {
        var frames = Frames(id);
        for (var index = 0; index < frames.Length; index++)
            if (frames[index].FrameType == RenderTreeFrameType.Element && frames[index].ElementName == element)
                return Handler(frames, index, index + frames[index].ElementSubtreeLength, attribute);
        throw new InvalidOperationException($"Element '{element}' was not rendered.");
    }

    private ulong InputHandler(int id, string label, int occurrence)
    {
        var frames = Frames(id);
        for (var index = 0; index < frames.Length; index++)
        {
            if (frames[index].FrameType != RenderTreeFrameType.Element || frames[index].ElementName != "label")
                continue;
            var end = index + frames[index].ElementSubtreeLength;
            var text = string.Concat(frames[(index + 1)..end]
                .Where(frame => frame.FrameType == RenderTreeFrameType.Text)
                .Select(frame => frame.TextContent)).Trim();
            if (text == label && occurrence-- == 0) return Handler(frames, index, end, "onchange");
        }
        throw new InvalidOperationException($"Input '{label}' was not rendered.");
    }

    private static ulong Handler(RenderTreeFrame[] frames, int start, int end, string attribute) =>
        frames[(start + 1)..end].First(frame =>
            frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeName == attribute).AttributeEventHandlerId;

    private RenderTreeFrame[] Frames(int id)
    {
        var frames = GetCurrentRenderTreeFrames(id);
        return frames.Array[..frames.Count];
    }
}
