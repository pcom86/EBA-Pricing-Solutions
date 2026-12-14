#nullable enable

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TenderTool.Application.Progress;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Progress;

namespace TenderTool.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddTenderToolInfrastructure(
        this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<StatePersistence>();
        services.AddScoped<IProgressFileCodec, ProgressFileCodec>();

        return services;
    }
}
