#nullable enable

using Microsoft.AspNetCore.Components;
using TenderTool.Domain.Categories;

namespace TenderTool.Web.Components.Benefits;

public partial class BenefitCategoryCopyControl
{
    [Parameter, EditorRequired] public string ProductCode { get; set; } = "";
    [Parameter] public int? SourceCode { get; set; }
    [Parameter] public bool Disabled { get; set; }
    [Parameter, EditorRequired] public Func<Task<bool>> Prepare { get; set; } = default!;
    [Parameter, EditorRequired] public Func<Func<Task>, Task> Execute { get; set; } = default!;
    [Parameter] public EventCallback<int> Copied { get; set; }

    private bool _busy;
    private string? _error;
    private Category? Target => CopyAction.Next(ProductCode, SourceCode);

    private async Task CopyAsync()
    {
        if (_busy || SourceCode is not { } source || Target is not { } target) return;
        var owner = CopyAction.ActiveQuote;
        _busy = true;
        _error = null;
        try
        {
            if (!await Prepare()) return;
            var ran = false;
            await Execute(async () =>
            {
                ran = true;
                bool copied;
                try
                {
                    copied = SourceCode == source && CopyAction.TryCopy(ProductCode, owner, source, target.Id.Value);
                }
                catch (InvalidOperationException exception)
                {
                    Logger.LogError(exception, "Benefit category copy failed.");
                    _error = "The benefit could not be copied.";
                    return;
                }
                if (!copied)
                {
                    _error = "The category allocation or active quote changed. Copy was not performed.";
                    return;
                }
                await Copied.InvokeAsync(target.Id.Value);
            });
            if (!ran) _error = "Another operation is in progress. Copy was not performed.";
        }
        finally { _busy = false; }
    }

    private static string Label(Category category) =>
        string.IsNullOrEmpty(category.Name) ? $"Category {category.Id.Value}" : category.Name;
}
