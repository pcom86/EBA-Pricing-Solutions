#nullable enable

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TenderTool.Application.Persistence;

namespace TenderTool.Infrastructure.Persistence;

public static class ApiAutosaveRegistration
{
    public static IServiceCollection AddFastApiAutosave(
        this IServiceCollection services,
        AutosaveClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        services.AddSingleton(options);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<StatePersistence>();
        services.AddScoped<IAutosaveRepository, ApiAutosaveRepository>();
        services.AddScoped<LocalAutosaveSession>();
        return services;
    }
}
