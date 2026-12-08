#nullable enable

namespace TenderTool.Application.Schemes;

public interface ISchemeReferenceDataAdministration
{
    Task<ReferenceDataChangeResult>
        CreateOptionAsync(
            CreateReferenceOptionCommand command,
            string actorId,
            CancellationToken cancellationToken = default);

    Task<ReferenceDataChangeResult>
        UpdateOptionAsync(
            UpdateReferenceOptionCommand command,
            string actorId,
            CancellationToken cancellationToken = default);

    Task<ReferenceDataChangeResult>
        CreateCommissionBandAsync(
            CreateCommissionBandCommand command,
            string actorId,
            CancellationToken cancellationToken = default);

    Task<ReferenceDataChangeResult>
        UpdateCommissionBandAsync(
            UpdateCommissionBandCommand command,
            string actorId,
            CancellationToken cancellationToken = default);

    Task<ReferenceDataVersion> PublishAsync(
        string actorId,
        string changeReason,
        CancellationToken cancellationToken = default);
}
