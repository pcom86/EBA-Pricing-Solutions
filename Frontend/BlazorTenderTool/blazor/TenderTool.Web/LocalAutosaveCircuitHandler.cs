#nullable enable

using Microsoft.AspNetCore.Components.Server.Circuits;
using TenderTool.Application.Persistence;

namespace TenderTool.Web;

public sealed class LocalAutosaveCircuitHandler(
    LocalAutosaveSession session, ILogger<LocalAutosaveCircuitHandler> logger) : CircuitHandler
{
    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken) =>
        UpdateConnectionAsync(true, cancellationToken);

    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken) =>
        UpdateConnectionAsync(false, cancellationToken);

    private async Task UpdateConnectionAsync(bool connected, CancellationToken cancellationToken)
    {
        try
        {
            await session.SetConnectionAsync(connected, cancellationToken);
        }
        catch (AutosaveException exception)
        {
            logger.LogWarning(exception, "Could not update local autosave connection lease.");
        }
    }
}
