#nullable enable

using System.Text.Json;
using TenderTool.Application.Persistence;
using TenderTool.Domain.Core;
using TenderTool.Infrastructure.PricingApi;

namespace TenderTool.Infrastructure.Persistence;

public sealed class ApiAutosaveRepository(
    IPricingApiClient api,
    StatePersistence persistence,
    AutosaveClientOptions options) : IAutosaveRepository
{
    public Task<AutosaveEntry> SaveAsync(
        AutosaveWrite write,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (write.WorkspaceId == Guid.Empty)
            {
                throw new AutosaveException("An autosave workspace identity is required.");
            }

            var snapshot = await persistence.SaveStateBytesAsync(write.State, cancellationToken);
            if (snapshot.Length > options.MaximumSnapshotBytes)
            {
                throw new AutosaveException("The autosave exceeds the configured snapshot size limit.");
            }

            var saved = await api.SaveAutosaveAsync(
                new AutosaveSaveRequest(
                    write.WorkspaceId,
                    write.ExpectedVersion,
                    Convert.ToBase64String(snapshot)),
                cancellationToken);
            return ToEntry(saved);
        }, cancellationToken);

    public Task<IReadOnlyList<AutosaveEntry>> ListRecoverableAsync(
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<IReadOnlyList<AutosaveEntry>>(async () =>
        {
            var response = await api.ListRecoverableAutosavesAsync(cancellationToken);
            return response.Autosaves.Select(ToEntry).ToArray();
        }, cancellationToken);

    public Task<AppState> LoadAsync(
        AutosaveEntry entry,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var response = await api.GetRecoverableAutosaveAsync(
                entry.WorkspaceId,
                entry.Version,
                cancellationToken);
            var snapshot = Convert.FromBase64String(response.SnapshotBase64);
            if (snapshot.Length > options.MaximumSnapshotBytes)
            {
                throw new AutosaveException("The autosave exceeds the configured snapshot size limit.");
            }

            return await persistence.LoadStateAnyAsync(snapshot, cancellationToken);
        }, cancellationToken);

    public Task ClearAsync(
        AutosaveEntry entry,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await api.ClearRecoverableAutosaveAsync(
                entry.WorkspaceId,
                entry.Version,
                cancellationToken);
            return true;
        }, cancellationToken);

    public Task ReleaseAsync(
        AutosaveEntry entry,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await api.ReleaseAutosaveAsync(
                entry.WorkspaceId,
                entry.Version,
                cancellationToken);
            return true;
        }, cancellationToken);

    private static AutosaveEntry ToEntry(AutosaveMetadataResponse response) =>
        new(response.WorkspaceId, response.Version, response.SavedAt);

    private static async Task<T> ExecuteAsync<T>(
        Func<Task<T>> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            return await operation();
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AutosaveException("The FastAPI autosave request timed out.", exception);
        }
        catch (Exception exception) when (
            exception is PricingApiException or HttpRequestException or JsonException
                or FormatException or InvalidDataException or IOException or ArgumentException
            )
        {
            throw new AutosaveException(
                "FastAPI autosave could not complete. The last committed snapshot was kept.",
                exception);
        }
    }
}
