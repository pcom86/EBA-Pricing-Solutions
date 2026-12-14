#nullable enable

namespace TenderTool.Infrastructure.PricingApi;

/// <summary>
/// Typed client for the GAP Pricing FastAPI service. All pricing traffic
/// between the front end and the engine goes through this boundary.
/// </summary>
public interface IPricingApiClient
{
    Task<bool> IsReadyAsync(CancellationToken cancellationToken = default);

    Task<SchemeReferenceOptionsResponse> GetSchemeReferenceOptionsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetSchemeReferenceAssignmentsAsync(
        string role,
        string quoteType,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetSchemeSecondaryIndustriesAsync(
        string primaryIndustry,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SchemeCommissionBandResponse>> GetSchemeCommissionBandsAsync(
        string commissionScale,
        string intermediary,
        CancellationToken cancellationToken = default);

    Task<SchemeReferenceImportResponse> ImportSchemeReferenceSnapshotAsync(
        SchemeReferenceImportRequest request,
        CancellationToken cancellationToken = default);

    Task<SnapshotsResponse> GetSnapshotsAsync(CancellationToken cancellationToken = default);

    Task<ProductsResponse> GetProductsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetReferenceDatasetsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Downloads a master-data parquet dataset. Caller disposes the stream.</summary>
    Task<Stream> GetReferenceDatasetAsync(
        string group,
        string name,
        CancellationToken cancellationToken = default);

    Task<UploadResponse> UploadAsync(
        Stream content,
        string fileName,
        CancellationToken cancellationToken = default);

    Task<ValidateResponse> ValidateAsync(
        ValidateRequest request,
        CancellationToken cancellationToken = default);

    Task<JobSubmitted> SubmitPricingJobAsync(
        JobRequest request,
        CancellationToken cancellationToken = default);

    Task<JobStatus> GetJobAsync(string jobId, CancellationToken cancellationToken = default);

    /// <summary>Polls the job until it reaches a terminal status.</summary>
    Task<JobStatus> WaitForJobAsync(string jobId, CancellationToken cancellationToken = default);

    Task<QuoteSummary> GetQuoteSummaryAsync(
        string resultId,
        CancellationToken cancellationToken = default);

    Task<MembersPage> GetQuoteMembersAsync(
        string resultId,
        string product,
        int offset = 0,
        int limit = 200,
        CancellationToken cancellationToken = default);

    Task<AutosaveMetadataResponse> SaveAutosaveAsync(
        AutosaveSaveRequest request,
        CancellationToken cancellationToken = default);

    Task<AutosaveListResponse> ListRecoverableAutosavesAsync(
        CancellationToken cancellationToken = default);

    Task<AutosaveSnapshotResponse> GetRecoverableAutosaveAsync(
        Guid workspaceId,
        long version,
        CancellationToken cancellationToken = default);

    Task ClearRecoverableAutosaveAsync(
        Guid workspaceId,
        long version,
        CancellationToken cancellationToken = default);

    Task ReleaseAutosaveAsync(
        Guid workspaceId,
        long version,
        CancellationToken cancellationToken = default);

    Task<LegacyAutosaveImportResponse> ImportLegacyAutosaveAsync(
        LegacyAutosaveImportRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> IsLegacyAutosaveMigrationCompleteAsync(
        string sourceFingerprint,
        CancellationToken cancellationToken = default);

    Task CompleteLegacyAutosaveMigrationAsync(
        string sourceFingerprint,
        CancellationToken cancellationToken = default);
}
