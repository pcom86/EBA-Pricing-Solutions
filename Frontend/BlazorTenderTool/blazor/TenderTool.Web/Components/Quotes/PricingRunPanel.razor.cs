#nullable enable

using Microsoft.AspNetCore.Components;
using TenderTool.Application.Import;
using TenderTool.Domain.Core;
using TenderTool.Domain.Products;
using TenderTool.Infrastructure.PricingApi;

namespace TenderTool.Web.Components.Quotes;

public partial class PricingRunPanel : IAsyncDisposable
{
    [Inject] private AppState State { get; set; } = default!;
    [Inject] private ProductRegistry Products { get; set; } = default!;
    [Inject] private IPricingApiClient PricingApi { get; set; } = default!;
    [Inject] private ILogger<PricingRunPanel> Logger { get; set; } = default!;

    private readonly CancellationTokenSource _stop = new();
    private Task? _operation;
    private bool _busy;
    private string? _error;
    private string? _apiStatus;
    private string _status = "Ready to run pricing.";
    private ValidateResponse? _validation;
    private QuoteSummary? _summary;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _apiStatus = await PricingApi.IsReadyAsync(_stop.Token)
                ? null
                : "Pricing engine is not ready; snapshot resolution failed on the server.";
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            _apiStatus = "Pricing engine is unreachable.";
        }
        catch (PricingApiException exception)
        {
            _apiStatus = $"Pricing engine check failed: {exception.Message}";
        }
    }

    private Task RunPricingAsync()
    {
        if (_busy || _stop.IsCancellationRequested) return Task.CompletedTask;
        _busy = true;
        _error = null;
        _validation = null;
        _summary = null;
        _status = "Building CTR for the active quote...";
        return _operation = ExecuteAsync();
    }

    private async Task ExecuteAsync()
    {
        try
        {
            var file = new CtrDownloadBuilder(Products).Current(State);

            _status = "Uploading CTR to the pricing engine...";
            using var stream = new MemoryStream(file.Content, writable: false);
            var upload = await PricingApi.UploadAsync(stream, file.FileName, _stop.Token);

            _status = "Validating input...";
            _validation = await PricingApi.ValidateAsync(
                new ValidateRequest(UploadId: upload.UploadId), _stop.Token);
            if (!_validation.Valid)
            {
                _status = "The pricing engine rejected the CTR.";
                return;
            }

            _status = "Pricing job submitted; waiting for the engine...";
            var submitted = await PricingApi.SubmitPricingJobAsync(
                new JobRequest(
                    UploadId: upload.UploadId,
                    BasisVersion: _validation.BasisVersion,
                    AssumptionVersion: _validation.AssumptionVersion,
                    IdempotencyKey: Guid.NewGuid().ToString("N")),
                _stop.Token);
            var job = await PricingApi.WaitForJobAsync(submitted.JobId, _stop.Token);
            if (job.Status != "succeeded" || job.ResultId is null)
            {
                _status = "Pricing job failed.";
                _error = job.Error is not null
                    ? $"{job.Error.Code}: {job.Error.Message}"
                    : "The pricing job did not produce a result.";
                return;
            }

            _summary = await PricingApi.GetQuoteSummaryAsync(job.ResultId, _stop.Token);
            _status = $"Pricing complete for {_summary.SchemeName}.";
        }
        catch (CtrExportBlockedException exception)
        {
            Logger.LogWarning("Pricing run blocked by product dependencies.");
            _error = exception.Message;
            _status = "Pricing run blocked.";
        }
        catch (PricingApiException exception)
        {
            Logger.LogWarning("Pricing API call failed ({Code}).", exception.Code);
            _error = $"{exception.Code}: {exception.Message}";
            _status = "Pricing run failed.";
        }
        catch (Exception exception) when (
            exception is IOException or InvalidOperationException or ArgumentException
                or HttpRequestException or System.Xml.XmlException)
        {
            Logger.LogWarning("Pricing run failed ({FailureType}).", exception.GetType().Name);
            _error = "CTR export or the pricing service call failed.";
            _status = "Pricing run failed.";
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            Logger.LogDebug("Pricing run cancelled with the page.");
        }
        finally { _busy = false; }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        if (_operation is not null) await _operation;
        _stop.Dispose();
    }
}
