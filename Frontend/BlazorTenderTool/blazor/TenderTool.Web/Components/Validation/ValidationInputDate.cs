#nullable enable

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;

namespace TenderTool.Web.Components.Validation;

public sealed class ValidationInputDate<TValue> : InputDate<TValue>
{
    [Parameter] public bool HasPresentationError { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (HasPresentationError) AdditionalAttributes = ValidationInputAttributes.WithError(AdditionalAttributes);
        base.BuildRenderTree(builder);
    }
}
