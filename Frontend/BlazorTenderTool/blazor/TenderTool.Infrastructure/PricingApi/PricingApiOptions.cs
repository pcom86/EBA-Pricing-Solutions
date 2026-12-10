#nullable enable

namespace TenderTool.Infrastructure.PricingApi;

public sealed class PricingApiOptions
{
    public const string SectionName = "PricingApi";

    public required string BaseUrl { get; set; }

    public int PollIntervalMilliseconds { get; set; } = 500;

    public int TimeoutSeconds { get; set; } = 120;

    public void Validate()
    {
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "PricingApi:BaseUrl must be an absolute http(s) URL.");
        }
    }
}
