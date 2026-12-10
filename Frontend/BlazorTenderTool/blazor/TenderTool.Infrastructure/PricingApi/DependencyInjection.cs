#nullable enable

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace TenderTool.Infrastructure.PricingApi;

public static class PricingApiDependencyInjection
{
    public static IServiceCollection AddPricingApiClient(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var options = configuration
            .GetSection(PricingApiOptions.SectionName)
            .Get<PricingApiOptions>()
            ?? throw new InvalidOperationException("PricingApi configuration is required.");
        options.Validate();
        services.AddSingleton(options);
        services.AddHttpClient<IPricingApiClient, PricingApiClient>(client =>
        {
            client.BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute);
            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        });
        return services;
    }
}
