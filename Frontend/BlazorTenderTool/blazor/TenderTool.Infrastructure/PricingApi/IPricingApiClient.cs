#nullable enable

namespace TenderTool.Infrastructure.PricingApi;

/// <summary>
/// Typed client for the GAP Pricing FastAPI service. All pricing traffic
/// between the front end and the engine goes through this boundary.
/// </summary>
public interface IPricingApiClient
{
    Task<bool> IsReadyAsync(CancellationToken cancellationToken = default);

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
}
