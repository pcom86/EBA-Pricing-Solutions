#nullable enable

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TenderTool.Application.Schemes;
using TenderTool.Application.Progress;
using TenderTool.Application.Schemes.Import;
using TenderTool.Infrastructure.Schemes;
using TenderTool.Infrastructure.Schemes.Import;
using TenderTool.Infrastructure.Schemes.Persistence;
using TenderTool.Infrastructure.Persistence;
using TenderTool.Infrastructure.Progress;

namespace TenderTool.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddTenderToolInfrastructure(
        this IServiceCollection services)
    {
        services.AddDbContext<ReferenceDataDbContext>(
            options => options.UseSqlite(
                ReferenceDataDatabaseOptions.CreateConnectionString()));
        services.AddScoped<
            ISchemeReferenceData,
            EfSchemeReferenceData>();
        services.AddScoped<
            ISchemeReferenceImporter,
            EfSchemeReferenceImporter>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<StatePersistence>();
        services.AddScoped<IProgressFileCodec, ProgressFileCodec>();

        return services;
    }
}
