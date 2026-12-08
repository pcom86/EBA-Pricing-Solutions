#nullable enable

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TenderTool.Application.Persistence;

namespace TenderTool.Infrastructure.Persistence;

public static class LocalAutosaveRegistration
{
    public static IServiceCollection AddLocalAutosave(
        this IServiceCollection services, AutosaveDatabaseOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.DatabasePath);
        if (options.Retention <= TimeSpan.Zero || options.SaveInterval <= TimeSpan.Zero
            || options.LeaseDuration <= options.SaveInterval || options.MaximumSnapshotBytes <= 0)
        {
            throw new ArgumentException("Local autosave timing and size options are invalid.", nameof(options));
        }

        services.AddSingleton(options);
        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContextFactory<AutosaveDbContext>(builder => builder.UseSqlite(
            new SqliteConnectionStringBuilder { DataSource = options.DatabasePath }.ToString()));
        services.AddScoped<StatePersistence>();
        services.AddScoped<IAutosaveRepository, SqliteAutosaveRepository>();
        services.AddScoped<LocalAutosaveSession>();
        return services;
    }
}
