#nullable enable

using System.Net;
using System.Text;
using System.Text.Json;
using TenderTool.Application.Schemes;
using TenderTool.Application.Schemes.Import;
using TenderTool.Infrastructure.PricingApi;
using TenderTool.Infrastructure.Schemes;

namespace TenderTool.Tests.PricingApi;

public sealed class PricingApiClientTests
{
    private static PricingApiClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> handler)
    {
        var http = new HttpClient(new StubHandler(handler))
        {
            BaseAddress = new Uri("http://pricing.test/"),
        };
        return new PricingApiClient(http, new PricingApiOptions
        {
            BaseUrl = "http://pricing.test/",
            PollIntervalMilliseconds = 1,
        });
    }

    private static HttpResponseMessage Json(object payload, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };

    [Fact]
    public void Options_rejects_relative_base_url()
    {
        var options = new PricingApiOptions { BaseUrl = "pricing-api" };
        Assert.Throws<InvalidOperationException>(() => options.Validate());
    }

    [Fact]
    public void Options_accepts_absolute_http_url()
    {
        var options = new PricingApiOptions { BaseUrl = "http://localhost:8000" };
        options.Validate();
    }

    [Fact]
    public void Bootstrap_client_uses_shared_api_configuration()
    {
        var options = new PricingApiOptions
        {
            BaseUrl = "http://localhost:8000",
            TimeoutSeconds = 37,
        };

        using var http = PricingApiHttpClient.Create(options);

        Assert.Equal(new Uri(options.BaseUrl), http.BaseAddress);
        Assert.Equal(TimeSpan.FromSeconds(37), http.Timeout);
    }

    [Fact]
    public async Task GetJobAsync_deserializes_job_status()
    {
        var client = CreateClient(_ => Json(new
        {
            id = "job-1",
            status = "running",
            phase = "pricing",
            result_id = (string?)null,
            error = (object?)null,
        }));

        var status = await client.GetJobAsync("job-1");

        Assert.Equal("job-1", status.Id);
        Assert.Equal("running", status.Status);
        Assert.Equal("pricing", status.Phase);
        Assert.Null(status.ResultId);
    }

    [Fact]
    public async Task GetSchemeReferenceOptionsAsync_deserializes_reference_contract()
    {
        var client = CreateClient(_ => Json(new
        {
            quote_types = new[]
            {
                new
                {
                    id = "c907b8d2-8e61-4d51-88ef-20c4df361909",
                    list = "QuoteType",
                    value = "Plan",
                    display_order = 1,
                    is_active = true,
                    concurrency_token = "token",
                },
            },
            quote_groups = Array.Empty<object>(),
            quote_numbers = new[] { 1, 2 },
            intermediaries = Array.Empty<object>(),
            branches = Array.Empty<object>(),
            commission_scales = Array.Empty<object>(),
            premium_frequencies = Array.Empty<object>(),
            fee_structures = Array.Empty<object>(),
            industries = Array.Empty<object>(),
            regions = Array.Empty<object>(),
            salary_definitions = Array.Empty<object>(),
            effective_data_minimum_date = "2022-01-01",
            calculation_minimum_date = "2022-02-01",
            commencement_minimum_date = "2022-03-01",
            version = new
            {
                version = 1,
                published_at = "2026-01-02T03:04:05+00:00",
                published_by = "admin",
                change_reason = "Bootstrap",
            },
        }));

        var result = await client.GetSchemeReferenceOptionsAsync();

        Assert.Equal("Plan", Assert.Single(result.QuoteTypes).Value);
        Assert.Equal(SchemeReferenceList.QuoteType, result.QuoteTypes[0].List);
        Assert.Equal(new DateOnly(2022, 1, 1), result.EffectiveDataMinimumDate);
        Assert.Equal(1, result.Version.Version);
    }

    [Fact]
    public async Task SchemeReferenceAssignments_escape_query_values()
    {
        HttpRequestMessage? captured = null;
        var client = CreateClient(request =>
        {
            captured = request;
            return Json(new[] { "Alice" });
        });

        var result = await client.GetSchemeReferenceAssignmentsAsync(
            "DOER", "Plan & Group");

        Assert.Equal(new[] { "Alice" }, result);
        Assert.Contains("role=DOER", captured!.RequestUri!.Query);
        Assert.Contains("quote_type=Plan%20%26%20Group", captured.RequestUri.Query);
    }

    [Fact]
    public async Task GetSchemeCommissionBandsAsync_accepts_decimal_strings_without_precision_loss()
    {
        var client = CreateClient(_ => Json(new[]
        {
            new
            {
                id = "c907b8d2-8e61-4d51-88ef-20c4df361909",
                commission_scale = "Standard",
                intermediary = "Broker A",
                band_number = 1,
                rate = "0.123456789012345678",
                threshold = "1000.25",
                is_active = true,
                concurrency_token = "token",
            },
        }));

        var band = Assert.Single(await client.GetSchemeCommissionBandsAsync(
            "Standard", "Broker A"));

        Assert.Equal(0.123456789012345678m, band.Rate);
        Assert.Equal(1000.25m, band.Threshold);
    }

    [Fact]
    public async Task ImportSchemeReferenceSnapshotAsync_sends_camel_case_snapshot()
    {
        HttpRequestMessage? captured = null;
        var client = CreateClient(request =>
        {
            captured = request;
            return Json(new
            {
                outcome = "Published",
                version = 1,
                source_checksum = new string('a', 64),
            });
        });
        var snapshot = new ValidatedSchemeReferenceSnapshot(
            "LegacyParquet",
            "source.xlsx",
            1,
            new DateOnly(2022, 1, 1),
            new DateOnly(2022, 1, 1),
            new DateOnly(2022, 1, 1),
            Array.Empty<ValidatedSchemeOption>(),
            Array.Empty<ValidatedDoerCheckerAssignment>(),
            Array.Empty<ValidatedSecondaryIndustry>(),
            Array.Empty<ValidatedCommissionBand>());

        var result = await client.ImportSchemeReferenceSnapshotAsync(
            new SchemeReferenceImportRequest(
                snapshot, new string('a', 64), "admin", "Bootstrap"));

        Assert.Equal("Published", result.Outcome);
        var body = await captured!.Content!.ReadAsStringAsync();
        Assert.Contains("\"sourceType\":\"LegacyParquet\"", body);
        Assert.Contains("\"effectiveDataMinimumDate\":\"2022-01-01\"", body);
    }

    [Fact]
    public async Task ApiSchemeReferenceImporter_maps_published_outcome()
    {
        var checksum = new string('a', 64);
        var client = CreateClient(_ => Json(new
        {
            outcome = "Published",
            version = 1,
            source_checksum = checksum,
        }));
        var snapshot = new ValidatedSchemeReferenceSnapshot(
            "LegacyParquet",
            "source.xlsx",
            1,
            new DateOnly(2022, 1, 1),
            new DateOnly(2022, 1, 1),
            new DateOnly(2022, 1, 1),
            Array.Empty<ValidatedSchemeOption>(),
            Array.Empty<ValidatedDoerCheckerAssignment>(),
            Array.Empty<ValidatedSecondaryIndustry>(),
            Array.Empty<ValidatedCommissionBand>());

        var result = await new ApiSchemeReferenceImporter(client).ImportAsync(
            snapshot, checksum, "admin", "Bootstrap");

        Assert.Equal(ReferenceDataImportOutcome.Published, result.Outcome);
        Assert.Equal(checksum, result.SourceChecksum);
    }

    [Fact]
    public async Task WaitForJobAsync_polls_until_terminal()
    {
        var calls = 0;
        var client = CreateClient(_ =>
        {
            calls++;
            var status = calls < 3 ? "running" : "succeeded";
            return Json(new
            {
                id = "job-1",
                status,
                phase = "pricing",
                result_id = status == "succeeded" ? "result-9" : null,
                error = (object?)null,
            });
        });

        var final = await client.WaitForJobAsync("job-1");

        Assert.Equal("succeeded", final.Status);
        Assert.Equal("result-9", final.ResultId);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task ValidateAsync_posts_request_and_maps_response()
    {
        HttpRequestMessage? captured = null;
        var client = CreateClient(request =>
        {
            captured = request;
            return Json(new
            {
                valid = true,
                input_name = "4.ctr",
                active_products = new[] { "gla", "gip" },
                warnings = Array.Empty<string>(),
                errors = Array.Empty<string>(),
                basis_version = "2025-01",
                assumption_version = "2025-01",
            });
        });

        var result = await client.ValidateAsync(new ValidateRequest(UploadId: "u-1"));

        Assert.True(result.Valid);
        Assert.Equal(new[] { "gla", "gip" }, result.ActiveProducts);
        Assert.Equal("2025-01", result.BasisVersion);
        Assert.NotNull(captured);
        Assert.Equal("/api/v1/quotes/validate", captured!.RequestUri!.AbsolutePath);
        var body = await captured.Content!.ReadAsStringAsync();
        Assert.Contains("\"upload_id\":\"u-1\"", body);
    }

    [Fact]
    public async Task Error_envelope_maps_to_PricingApiException()
    {
        var client = CreateClient(_ => Json(
            new { error = new { code = "SNAPSHOT_NOT_FOUND", message = "No basis v9" } },
            HttpStatusCode.NotFound));

        var ex = await Assert.ThrowsAsync<PricingApiException>(
            () => client.GetSnapshotsAsync());

        Assert.Equal("SNAPSHOT_NOT_FOUND", ex.Code);
        Assert.Equal(404, ex.StatusCode);
        Assert.Equal("No basis v9", ex.Message);
    }

    [Fact]
    public async Task Non_json_error_maps_to_http_error()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent("bad gateway", Encoding.UTF8, "text/plain"),
        });

        var ex = await Assert.ThrowsAsync<PricingApiException>(
            () => client.GetProductsAsync());

        Assert.Equal("HTTP_ERROR", ex.Code);
        Assert.Equal(502, ex.StatusCode);
    }

    [Fact]
    public async Task GetQuoteMembersAsync_passes_paging_query()
    {
        HttpRequestMessage? captured = null;
        var client = CreateClient(request =>
        {
            captured = request;
            return Json(new
            {
                result_id = "r-1",
                product = "gla",
                offset = 40,
                limit = 20,
                total = 100,
                columns = new[] { "member_id" },
                rows = new[] { new Dictionary<string, object> { ["member_id"] = "m1" } },
            });
        });

        var page = await client.GetQuoteMembersAsync("r-1", "gla", offset: 40, limit: 20);

        Assert.Equal(100, page.Total);
        Assert.Equal("m1", page.Rows[0]["member_id"].GetString());
        Assert.Contains("product=gla", captured!.RequestUri!.Query);
        Assert.Contains("offset=40", captured.RequestUri!.Query);
        Assert.Contains("limit=20", captured.RequestUri!.Query);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
