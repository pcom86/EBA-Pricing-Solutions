#nullable enable

namespace TenderTool.Infrastructure.PricingApi;

public static class PricingApiHttpClient
{
    public static HttpClient Create(PricingApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        var client = new HttpClient();
        Configure(client, options);
        return client;
    }

    public static void Configure(HttpClient client, PricingApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        client.BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute);
        client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
    }
}
