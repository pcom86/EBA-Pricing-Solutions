#nullable enable

namespace TenderTool.Application.Schemes.Import;

/// <summary>
/// Bootstraps the reference data from a validated snapshot. Publication is
/// all-or-nothing: no partial rows or versions may be left behind on failure.
/// </summary>
public interface ISchemeReferenceImporter
{
    Task<ReferenceDataImportResult> ImportAsync(
        ValidatedSchemeReferenceSnapshot snapshot,
        string sourceChecksum,
        string actorId,
        string changeReason,
        CancellationToken cancellationToken = default);
}
