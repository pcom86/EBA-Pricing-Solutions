#nullable enable

using System.Net.Http.Json;
using System.Text.Json;

namespace TenderTool.Infrastructure.PricingApi;

public sealed class PricingApiClient(HttpClient http, PricingApiOptions options) : IPricingApiClient
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly HashSet<string> TerminalStatuses =
        new(StringComparer.Ordinal) { "succeeded", "failed" };

    private readonly HttpClient _http = http;
    private readonly PricingApiOptions _options = options;

    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken = default)
    {
        var ready = await SendAsync<ReadyResponse>(
            HttpMethod.Get, "health/ready", cancellationToken).ConfigureAwait(false);
        return ready?.Ready ?? false;
    }

    public Task<SchemeReferenceOptionsResponse> GetSchemeReferenceOptionsAsync(
        CancellationToken cancellationToken = default) =>
        GetRequiredAsync<SchemeReferenceOptionsResponse>(
            "api/v1/scheme-reference/options", cancellationToken);

    public Task<IReadOnlyList<string>> GetSchemeReferenceAssignmentsAsync(
        string role,
        string quoteType,
        CancellationToken cancellationToken = default) =>
        GetRequiredAsync<IReadOnlyList<string>>(
            "api/v1/scheme-reference/assignments"
            + $"?role={Uri.EscapeDataString(role)}"
            + $"&quote_type={Uri.EscapeDataString(quoteType)}",
            cancellationToken);

    public Task<IReadOnlyList<string>> GetSchemeSecondaryIndustriesAsync(
        string primaryIndustry,
        CancellationToken cancellationToken = default) =>
        GetRequiredAsync<IReadOnlyList<string>>(
            "api/v1/scheme-reference/secondary-industries"
            + $"?primary_industry={Uri.EscapeDataString(primaryIndustry)}",
            cancellationToken);

    public Task<IReadOnlyList<SchemeCommissionBandResponse>>
        GetSchemeCommissionBandsAsync(
            string commissionScale,
            string intermediary,
            CancellationToken cancellationToken = default) =>
        GetRequiredAsync<IReadOnlyList<SchemeCommissionBandResponse>>(
            "api/v1/scheme-reference/commission-bands"
            + $"?commission_scale={Uri.EscapeDataString(commissionScale)}"
            + $"&intermediary={Uri.EscapeDataString(intermediary)}",
            cancellationToken);

    public Task<SchemeReferenceImportResponse> ImportSchemeReferenceSnapshotAsync(
        SchemeReferenceImportRequest request,
        CancellationToken cancellationToken = default) =>
        PostRequiredAsync<SchemeReferenceImportRequest, SchemeReferenceImportResponse>(
            "api/v1/scheme-reference/import", request, cancellationToken);

    public Task<SnapshotsResponse> GetSnapshotsAsync(CancellationToken cancellationToken = default) =>
        GetRequiredAsync<SnapshotsResponse>("api/v1/snapshots", cancellationToken);

    public Task<ProductsResponse> GetProductsAsync(CancellationToken cancellationToken = default) =>
        GetRequiredAsync<ProductsResponse>("api/v1/products", cancellationToken);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetReferenceDatasetsAsync(
        CancellationToken cancellationToken = default) =>
        GetRequiredAsync<IReadOnlyDictionary<string, IReadOnlyList<string>>>(
            "api/v1/reference/datasets", cancellationToken);

    public async Task<Stream> GetReferenceDatasetAsync(
        string group,
        string name,
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync(
            $"api/v1/reference/{Uri.EscapeDataString(group)}/{Uri.EscapeDataString(name)}",
            HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            await ThrowApiErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        // ParquetReader requires a seekable stream; network streams are not.
        var buffer = new MemoryStream();
        await response.Content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        buffer.Position = 0;
        return buffer;
    }

    public async Task<UploadResponse> UploadAsync(
        Stream content,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent();
        using var stream = new StreamContent(content);
        form.Add(stream, "file", fileName);
        using var response = await _http.PostAsync("api/v1/uploads", form, cancellationToken)
            .ConfigureAwait(false);
        return await ReadRequiredAsync<UploadResponse>(response, cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<ValidateResponse> ValidateAsync(
        ValidateRequest request,
        CancellationToken cancellationToken = default) =>
        PostRequiredAsync<ValidateRequest, ValidateResponse>(
            "api/v1/quotes/validate", request, cancellationToken);

    public Task<JobSubmitted> SubmitPricingJobAsync(
        JobRequest request,
        CancellationToken cancellationToken = default) =>
        PostRequiredAsync<JobRequest, JobSubmitted>(
            "api/v1/jobs", request, cancellationToken);

    public Task<JobStatus> GetJobAsync(string jobId, CancellationToken cancellationToken = default) =>
        GetRequiredAsync<JobStatus>($"api/v1/jobs/{Uri.EscapeDataString(jobId)}", cancellationToken);

    public async Task<JobStatus> WaitForJobAsync(
        string jobId,
        CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var status = await GetJobAsync(jobId, cancellationToken).ConfigureAwait(false);
            if (TerminalStatuses.Contains(status.Status))
            {
                return status;
            }

            await Task.Delay(_options.PollIntervalMilliseconds, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public Task<QuoteSummary> GetQuoteSummaryAsync(
        string resultId,
        CancellationToken cancellationToken = default) =>
        GetRequiredAsync<QuoteSummary>(
            $"api/v1/quotes/{Uri.EscapeDataString(resultId)}", cancellationToken);

    public Task<MembersPage> GetQuoteMembersAsync(
        string resultId,
        string product,
        int offset = 0,
        int limit = 200,
        CancellationToken cancellationToken = default) =>
        GetRequiredAsync<MembersPage>(
            $"api/v1/quotes/{Uri.EscapeDataString(resultId)}/members" +
            $"?product={Uri.EscapeDataString(product)}&offset={offset}&limit={limit}",
            cancellationToken);

    public Task<AutosaveMetadataResponse> SaveAutosaveAsync(
        AutosaveSaveRequest request,
        CancellationToken cancellationToken = default) =>
        PostRequiredAsync<AutosaveSaveRequest, AutosaveMetadataResponse>(
            "api/v1/autosaves", request, cancellationToken);

    public Task<AutosaveListResponse> ListRecoverableAutosavesAsync(
        CancellationToken cancellationToken = default) =>
        GetRequiredAsync<AutosaveListResponse>(
            "api/v1/autosaves/recoverable", cancellationToken);

    public Task<AutosaveSnapshotResponse> GetRecoverableAutosaveAsync(
        Guid workspaceId,
        long version,
        CancellationToken cancellationToken = default) =>
        GetRequiredAsync<AutosaveSnapshotResponse>(
            $"api/v1/autosaves/{workspaceId:D}?version={version}", cancellationToken);

    public Task ClearRecoverableAutosaveAsync(
        Guid workspaceId,
        long version,
        CancellationToken cancellationToken = default) =>
        SendNoContentAsync(
            HttpMethod.Delete,
            $"api/v1/autosaves/{workspaceId:D}?version={version}",
            cancellationToken);

    public Task ReleaseAutosaveAsync(
        Guid workspaceId,
        long version,
        CancellationToken cancellationToken = default) =>
        PostNoContentAsync(
            $"api/v1/autosaves/{workspaceId:D}/release",
            new AutosaveReleaseRequest(version),
            cancellationToken);

    public Task<LegacyAutosaveImportResponse> ImportLegacyAutosaveAsync(
        LegacyAutosaveImportRequest request,
        CancellationToken cancellationToken = default) =>
        PostRequiredAsync<LegacyAutosaveImportRequest, LegacyAutosaveImportResponse>(
            "api/v1/autosaves/legacy/import", request, cancellationToken);

    public async Task<bool> IsLegacyAutosaveMigrationCompleteAsync(
        string sourceFingerprint,
        CancellationToken cancellationToken = default)
    {
        var response = await GetRequiredAsync<AutosaveMigrationResponse>(
            $"api/v1/autosaves/legacy-migrations/{Uri.EscapeDataString(sourceFingerprint)}",
            cancellationToken).ConfigureAwait(false);
        return response.Completed;
    }

    public Task CompleteLegacyAutosaveMigrationAsync(
        string sourceFingerprint,
        CancellationToken cancellationToken = default) =>
        SendNoContentAsync(
            HttpMethod.Post,
            $"api/v1/autosaves/legacy-migrations/{Uri.EscapeDataString(sourceFingerprint)}/complete",
            cancellationToken);

    private async Task<T> GetRequiredAsync<T>(string path, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(path, cancellationToken).ConfigureAwait(false);
        return await ReadRequiredAsync<T>(response, cancellationToken).ConfigureAwait(false);
    }

    private Task PostNoContentAsync<TRequest>(
        string path,
        TRequest body,
        CancellationToken cancellationToken) =>
        SendNoContentAsync(
            HttpMethod.Post,
            path,
            cancellationToken,
            JsonContent.Create(body, options: JsonOptions));

    private async Task SendNoContentAsync(
        HttpMethod method,
        string path,
        CancellationToken cancellationToken,
        HttpContent? content = null)
    {
        using (content)
        using (var request = new HttpRequestMessage(method, path) { Content = content })
        using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
        {
            if (!response.IsSuccessStatusCode)
            {
                await ThrowApiErrorAsync(response, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<TResponse> PostRequiredAsync<TRequest, TResponse>(
        string path,
        TRequest body,
        CancellationToken cancellationToken)
    {
        using var response = await _http.PostAsJsonAsync(path, body, JsonOptions, cancellationToken)
            .ConfigureAwait(false);
        return await ReadRequiredAsync<TResponse>(response, cancellationToken).ConfigureAwait(false);
    }

    private async Task<T?> SendAsync<T>(
        HttpMethod method,
        string path,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            await ThrowApiErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        return await response.Content
            .ReadFromJsonAsync<T>(JsonOptions, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<T> ReadRequiredAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            await ThrowApiErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var payload = await response.Content
            .ReadFromJsonAsync<T>(JsonOptions, cancellationToken)
            .ConfigureAwait(false);
        return payload
            ?? throw new PricingApiException(
                "EMPTY_RESPONSE", "The pricing API returned an empty response.", 0);
    }

    private static async Task ThrowApiErrorAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var statusCode = (int)response.StatusCode;
        try
        {
            var envelope = await response.Content
                .ReadFromJsonAsync<ApiErrorEnvelope>(JsonOptions, cancellationToken)
                .ConfigureAwait(false);
            if (envelope?.Error is { } error)
            {
                throw new PricingApiException(
                    error.Code ?? "API_ERROR",
                    error.Message ?? $"The pricing API returned HTTP {statusCode}.",
                    statusCode);
            }
        }
        catch (JsonException)
        {
            // Non-JSON error body — fall through to a generic exception.
        }

        throw new PricingApiException(
            "HTTP_ERROR", $"The pricing API returned HTTP {statusCode}.", statusCode);
    }
}
