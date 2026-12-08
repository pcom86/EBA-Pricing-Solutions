#nullable enable

using Microsoft.EntityFrameworkCore;

namespace TenderTool.Infrastructure.Persistence;

public sealed class AutosaveDbContext(DbContextOptions<AutosaveDbContext> options) : DbContext(options)
{
    public DbSet<AutosaveEntity> Autosaves => Set<AutosaveEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<AutosaveEntity>();
        entity.HasKey(snapshot => snapshot.WorkspaceId);
        entity.Property(snapshot => snapshot.Version).IsConcurrencyToken();
        entity.Property(snapshot => snapshot.Snapshot).IsRequired();
        entity.HasIndex(snapshot => snapshot.SavedAtTicks);
    }
}
