#nullable enable

using Microsoft.AspNetCore.Components;
using TenderTool.Application.Claims;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Claims;
using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;

namespace TenderTool.Web.Components.Claims;

public partial class ClaimsProductEditor
{
    [Inject] private ClaimsExperienceEditor Editor { get; set; } = default!;
    [Inject] private ILogger<ClaimsProductEditor> Logger { get; set; } = default!;
    [Parameter, EditorRequired] public Quote Quote { get; set; } = default!;
    [Parameter, EditorRequired] public Product Product { get; set; } = default!;
    [Parameter] public EventCallback Saved { get; set; }

    private ClaimsProductHistory? _draft;
    private bool _busy;
    private string? _error;
    private string _status = "Changes are saved when you select Save claims experience.";
    private string InsurerChangeValue => _draft?.InsurerChanged switch
    {
        true => "true",
        false => "false",
        _ => ""
    };

    protected override void OnInitialized() => _draft = Editor.Load(Quote, Product.Code);

    private void Add() => _draft!.Periods.Add(new ClaimsPeriod());
    private void Remove(int index) => _draft!.Periods.RemoveAt(index);

    private void ChangeInsurer(ChangeEventArgs args)
    {
        switch (args.Value?.ToString())
        {
            case "true": _draft!.InsurerChanged = true; break;
            case "false": _draft!.InsurerChanged = false; break;
            case "": _draft!.InsurerChanged = null; break;
            default: _error = "Choose whether the insurer changed."; break;
        }
    }

    private async Task SaveAsync()
    {
        if (_busy || _draft is null) return;
        _busy = true;
        _error = null;
        try
        {
            await Editor.SaveAsync(Quote, _draft);
            _status = "Claims experience saved locally.";
            await Saved.InvokeAsync();
        }
        catch (AutosaveException exception)
        {
            Logger.LogWarning(exception, "Claims experience could not be saved.");
            _error = "Local saving failed. Retry before closing the application.";
            await Saved.InvokeAsync();
        }
        catch (InvalidOperationException exception)
        {
            Logger.LogWarning(exception, "Claims experience could not be updated.");
            _error = "The active quote or product changed. Reopen this editor.";
        }
        finally { _busy = false; }
    }
}
