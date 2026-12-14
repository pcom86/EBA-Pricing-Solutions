#nullable enable

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TenderTool.Application.Schemes;
using TenderTool.Application.Schemes.Import;
using TenderTool.Infrastructure.Schemes;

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
            PricingApiHttpClient.Configure(client, options));
        services.AddScoped<ISchemeReferenceData, ApiSchemeReferenceData>();
        services.AddScoped<ISchemeReferenceImporter, ApiSchemeReferenceImporter>();
        return services;
    }
}
