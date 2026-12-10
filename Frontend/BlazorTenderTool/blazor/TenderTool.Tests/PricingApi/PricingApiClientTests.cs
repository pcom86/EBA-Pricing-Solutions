#nullable enable

using System.Net;
using System.Text;
using System.Text.Json;
using TenderTool.Infrastructure.PricingApi;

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
