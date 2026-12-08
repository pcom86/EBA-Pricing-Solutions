#nullable enable

using Microsoft.EntityFrameworkCore;
using TenderTool.Infrastructure.Schemes.Persistence.Entities;

namespace TenderTool.Infrastructure.Schemes.Persistence;

public sealed class ReferenceDataDbContext(
    DbContextOptions<ReferenceDataDbContext> options)
    : DbContext(options)
{
    public DbSet<ReferenceOptionEntity> ReferenceOptions =>
        Set<ReferenceOptionEntity>();

    public DbSet<CommissionBandEntity> CommissionBands =>
        Set<CommissionBandEntity>();

    public DbSet<SecondaryIndustryEntity>
        SecondaryIndustries =>
            Set<SecondaryIndustryEntity>();

    public DbSet<DoerCheckerAssignmentEntity>
        DoerCheckerAssignments =>
            Set<DoerCheckerAssignmentEntity>();

    public DbSet<ReferenceDataSettingsEntity>
        ReferenceDataSettings =>
            Set<ReferenceDataSettingsEntity>();

    public DbSet<ReferenceDataVersionEntity>
        ReferenceDataVersions =>
            Set<ReferenceDataVersionEntity>();

    public DbSet<ReferenceDataAuditEntity>
        ReferenceDataAudits =>
            Set<ReferenceDataAuditEntity>();

    protected override void OnModelCreating(
        ModelBuilder modelBuilder)
    {
        ConfigureReferenceOption(modelBuilder);
        ConfigureCommissionBand(modelBuilder);
        ConfigureSecondaryIndustry(modelBuilder);
        ConfigureDoerChecker(modelBuilder);
        ConfigureSettings(modelBuilder);
        ConfigureVersion(modelBuilder);
        ConfigureAudit(modelBuilder);
    }

    private static void ConfigureReferenceOption(
        ModelBuilder modelBuilder)
    {
        var entity =
            modelBuilder.Entity<ReferenceOptionEntity>();

        entity.ToTable("ReferenceOptions");

        entity.HasKey(value => value.Id);

        entity.Property(value => value.List)
            .HasConversion<string>()
            .HasMaxLength(64)
            .IsRequired();

        entity.Property(value => value.Value)
            .HasMaxLength(250)
            .IsRequired();

        entity.Property(value => value.NormalizedValue)
            .HasMaxLength(250)
            .IsRequired();

        ConfigureAuditFields(entity);

        entity.HasIndex(
                value => new
                {
                    value.List,
                    value.NormalizedValue,
                })
            .IsUnique();

        entity.HasIndex(
            value => new
            {
                value.List,
                value.IsActive,
                value.DisplayOrder,
            });
    }

    private static void ConfigureCommissionBand(
        ModelBuilder modelBuilder)
    {
        var entity =
            modelBuilder.Entity<CommissionBandEntity>();

        entity.ToTable("CommissionBands");

        entity.HasKey(value => value.Id);

        entity.Property(value => value.CommissionScale)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(
                value => value.NormalizedCommissionScale)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(value => value.Intermediary)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(
                value => value.NormalizedIntermediary)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(value => value.Rate)
            .HasPrecision(18, 8);

        entity.Property(value => value.Threshold)
            .HasPrecision(18, 2);

        ConfigureAuditFields(entity);

        entity.HasIndex(
                value => new
                {
                    value.NormalizedCommissionScale,
                    value.NormalizedIntermediary,
                    value.BandNumber,
                })
            .IsUnique();
    }

    private static void ConfigureSecondaryIndustry(
        ModelBuilder modelBuilder)
    {
        var entity =
            modelBuilder.Entity<SecondaryIndustryEntity>();

        entity.ToTable("SecondaryIndustries");

        entity.HasKey(value => value.Id);

        entity.Property(value => value.Value)
            .HasMaxLength(250)
            .IsRequired();

        entity.Property(value => value.NormalizedValue)
            .HasMaxLength(250)
            .IsRequired();

        ConfigureAuditFields(entity);

        entity.HasOne(value => value.PrimaryIndustry)
            .WithMany()
            .HasForeignKey(value => value.PrimaryIndustryId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasIndex(
                value => new
                {
                    value.PrimaryIndustryId,
                    value.NormalizedValue,
                })
            .IsUnique();
    }

    private static void ConfigureDoerChecker(
        ModelBuilder modelBuilder)
    {
        var entity =
            modelBuilder.Entity<DoerCheckerAssignmentEntity>();

        entity.ToTable("DoerCheckerAssignments");

        entity.HasKey(value => value.Id);

        entity.Property(value => value.Role)
            .HasMaxLength(20)
            .IsRequired();

        entity.Property(value => value.NormalizedRole)
            .HasMaxLength(20)
            .IsRequired();

        entity.Property(value => value.QuoteType)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(value => value.NormalizedQuoteType)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(value => value.Name)
            .HasMaxLength(200)
            .IsRequired();

        entity.Property(value => value.NormalizedName)
            .HasMaxLength(200)
            .IsRequired();

        ConfigureAuditFields(entity);

        entity.HasIndex(
                value => new
                {
                    value.NormalizedRole,
                    value.NormalizedQuoteType,
                    value.NormalizedName,
                })
            .IsUnique();
    }

    private static void ConfigureSettings(
        ModelBuilder modelBuilder)
    {
        var entity =
            modelBuilder.Entity<ReferenceDataSettingsEntity>();

        entity.ToTable("ReferenceDataSettings");

        entity.HasKey(value => value.Id);

        entity.Property(value => value.ModifiedBy)
            .HasMaxLength(200)
            .IsRequired();

        entity.Property(value => value.ConcurrencyToken)
            .HasMaxLength(64)
            .IsRequired()
            .IsConcurrencyToken();
    }

    private static void ConfigureVersion(
        ModelBuilder modelBuilder)
    {
        var entity =
            modelBuilder.Entity<ReferenceDataVersionEntity>();

        entity.ToTable("ReferenceDataVersions");

        entity.HasKey(value => value.Id);

        entity.Property(value => value.PublishedBy)
            .HasMaxLength(200)
            .IsRequired();

        entity.Property(value => value.ChangeReason)
            .HasMaxLength(1000);

        entity.Property(value => value.SourceType)
            .HasMaxLength(50);

        entity.Property(value => value.SourceName)
            .HasMaxLength(260);

        entity.Property(value => value.SourceChecksum)
            .HasMaxLength(64);

        entity.HasIndex(value => value.Version)
            .IsUnique();

        entity.HasIndex(value => value.SourceChecksum);
    }

    private static void ConfigureAudit(
        ModelBuilder modelBuilder)
    {
        var entity =
            modelBuilder.Entity<ReferenceDataAuditEntity>();

        entity.ToTable("ReferenceDataAudits");

        entity.HasKey(value => value.Id);

        entity.Property(value => value.EntityType)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(value => value.EntityId)
            .HasMaxLength(100)
            .IsRequired();

        entity.Property(value => value.Operation)
            .HasMaxLength(50)
            .IsRequired();

        entity.Property(value => value.ActorId)
            .HasMaxLength(200)
            .IsRequired();

        entity.Property(value => value.ChangeReason)
            .HasMaxLength(1000)
            .IsRequired();

        entity.HasIndex(value => value.OccurredAt);

        entity.HasIndex(
            value => new
            {
                value.EntityType,
                value.EntityId,
            });
    }

    private static void ConfigureAuditFields<TEntity>(
        Microsoft.EntityFrameworkCore.Metadata.Builders
            .EntityTypeBuilder<TEntity> entity)
        where TEntity : AuditedReferenceEntity
    {
        entity.Property(value => value.CreatedBy)
            .HasMaxLength(200)
            .IsRequired();

        entity.Property(value => value.ModifiedBy)
            .HasMaxLength(200)
            .IsRequired();

        entity.Property(value => value.ConcurrencyToken)
            .HasMaxLength(64)
            .IsRequired()
            .IsConcurrencyToken();
    }
}
