#nullable enable

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TenderTool.Infrastructure.Schemes.Persistence;

public sealed class ReferenceDataDbContextFactory
    : IDesignTimeDbContextFactory<ReferenceDataDbContext>
{
    public ReferenceDataDbContext CreateDbContext(
        string[] args)
    {
        var options =
            new DbContextOptionsBuilder<
                ReferenceDataDbContext>();

        options.UseSqlite(
            ReferenceDataDatabaseOptions
                .CreateConnectionString());

        return new ReferenceDataDbContext(
            options.Options);
    }
}
