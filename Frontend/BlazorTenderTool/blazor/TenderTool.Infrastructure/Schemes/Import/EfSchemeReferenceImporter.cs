#nullable enable

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Schemes;
using TenderTool.Application.Schemes.Import;
using TenderTool.Infrastructure.Schemes.Persistence;
using TenderTool.Infrastructure.Schemes.Persistence.Entities;

namespace TenderTool.Infrastructure.Schemes.Import;

public sealed class EfSchemeReferenceImporter(
    ReferenceDataDbContext dbContext,
    TimeProvider timeProvider) : ISchemeReferenceImporter
{
    private const int MaxActorLength = 200;
    private const int MaxChangeReasonLength = 1000;
    private const int Sha256HexLength = 64;
    private const string AuditEntityType = "ReferenceDataVersion";
    private const string AuditOperation = "Import";
    private const long BootstrapVersion = 1;

    public async Task<ReferenceDataImportResult> ImportAsync(
        ValidatedSchemeReferenceSnapshot snapshot,
        string sourceChecksum,
        string actorId,
        string changeReason,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ValidateRequest(sourceChecksum, actorId, changeReason);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var published = await dbContext.ReferenceDataVersions
            .AsNoTracking()
            .OrderByDescending(value => value.Version)
            .ThenByDescending(value => value.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (published is not null)
        {
            if (string.Equals(
                    published.SourceChecksum,
                    sourceChecksum,
                    StringComparison.Ordinal))
            {
                return new ReferenceDataImportResult(
                    ReferenceDataImportOutcome.AlreadyPublished,
                    published.Version,
                    sourceChecksum);
            }

            throw new ReferenceDataImportRejectedException(
                $"Reference data is already published as version {published.Version} " +
                "from a different source. The import was rejected and no data was changed.");
        }

        if (await HasReferenceRowsAsync(cancellationToken))
        {
            throw new ReferenceDataImportRejectedException(
                "Reference-data rows exist without a published version. " +
                "The import was rejected and no data was changed.");
        }

        var now = timeProvider.GetUtcNow();

        await UpsertSettingsAsync(snapshot, actorId, now, cancellationToken);
        var primaryIndustries = AddOptions(snapshot, actorId, now);
        AddDoerCheckers(snapshot, actorId, now);
        AddSecondaryIndustries(snapshot, primaryIndustries, actorId, now);
        AddCommissionBands(snapshot, actorId, now);

        dbContext.ReferenceDataVersions.Add(new ReferenceDataVersionEntity
        {
            Version = BootstrapVersion,
            PublishedAt = now,
            PublishedBy = actorId,
            ChangeReason = changeReason,
            SourceType = snapshot.SourceType,
            SourceName = snapshot.SourceName,
            SourceChecksum = sourceChecksum,
            SourceSchemaVersion = snapshot.SourceSchemaVersion,
        });

        dbContext.ReferenceDataAudits.Add(new ReferenceDataAuditEntity
        {
            EntityType = AuditEntityType,
            EntityId = BootstrapVersion.ToString(
                System.Globalization.CultureInfo.InvariantCulture),
            Operation = AuditOperation,
            AfterJson = JsonSerializer.Serialize(new ImportAuditPayload(
                snapshot.SourceType,
                snapshot.SourceName,
                snapshot.SourceSchemaVersion,
                sourceChecksum,
                snapshot.Options.Count,
                snapshot.DoerCheckerAssignments.Count,
                snapshot.SecondaryIndustries.Count,
                snapshot.CommissionBands.Count)),
            ActorId = actorId,
            ChangeReason = changeReason,
            OccurredAt = now,
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ReferenceDataImportResult(
            ReferenceDataImportOutcome.Published,
            BootstrapVersion,
            sourceChecksum);
    }

    private async Task<bool> HasReferenceRowsAsync(
        CancellationToken cancellationToken) =>
        await dbContext.ReferenceOptions.AnyAsync(cancellationToken)
        || await dbContext.DoerCheckerAssignments.AnyAsync(cancellationToken)
        || await dbContext.SecondaryIndustries.AnyAsync(cancellationToken)
        || await dbContext.CommissionBands.AnyAsync(cancellationToken);

    private async Task UpsertSettingsAsync(
        ValidatedSchemeReferenceSnapshot snapshot,
        string actorId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var settings = await dbContext.ReferenceDataSettings
            .SingleOrDefaultAsync(
                value => value.Id == ReferenceDataSettingsEntity.SingletonId,
                cancellationToken);

        if (settings is null)
        {
            settings = new ReferenceDataSettingsEntity();
            dbContext.ReferenceDataSettings.Add(settings);
        }

        settings.EffectiveDataMinimumDate = snapshot.EffectiveDataMinimumDate;
        settings.CalculationMinimumDate = snapshot.CalculationMinimumDate;
        settings.CommencementMinimumDate = snapshot.CommencementMinimumDate;
        settings.ModifiedAt = now;
        settings.ModifiedBy = actorId;
        settings.ConcurrencyToken = Guid.NewGuid().ToString("N");
    }

    private List<ReferenceOptionEntity> AddOptions(
        ValidatedSchemeReferenceSnapshot snapshot,
        string actorId,
        DateTimeOffset now)
    {
        var primaryIndustries = new List<ReferenceOptionEntity>();

        foreach (var option in snapshot.Options)
        {
            var entity = new ReferenceOptionEntity
            {
                List = option.List,
                Value = option.Value,
                NormalizedValue = option.NormalizedValue,
                DisplayOrder = option.DisplayOrder,
                CreatedAt = now,
                CreatedBy = actorId,
                ModifiedAt = now,
                ModifiedBy = actorId,
            };

            dbContext.ReferenceOptions.Add(entity);

            if (option.List == SchemeReferenceList.PrimaryIndustry)
            {
                primaryIndustries.Add(entity);
            }
        }

        return primaryIndustries;
    }

    private void AddDoerCheckers(
        ValidatedSchemeReferenceSnapshot snapshot,
        string actorId,
        DateTimeOffset now)
    {
        foreach (var assignment in snapshot.DoerCheckerAssignments)
        {
            dbContext.DoerCheckerAssignments.Add(new DoerCheckerAssignmentEntity
            {
                Role = assignment.Role,
                NormalizedRole = assignment.NormalizedRole,
                QuoteType = assignment.QuoteType,
                NormalizedQuoteType = assignment.NormalizedQuoteType,
                Name = assignment.Name,
                NormalizedName = assignment.NormalizedName,
                DisplayOrder = assignment.DisplayOrder,
                CreatedAt = now,
                CreatedBy = actorId,
                ModifiedAt = now,
                ModifiedBy = actorId,
            });
        }
    }

    private void AddSecondaryIndustries(
        ValidatedSchemeReferenceSnapshot snapshot,
        IReadOnlyList<ReferenceOptionEntity> primaryIndustries,
        string actorId,
        DateTimeOffset now)
    {
        foreach (var secondary in snapshot.SecondaryIndustries)
        {
            var primary = primaryIndustries.SingleOrDefault(value =>
                value.NormalizedValue == secondary.NormalizedPrimaryIndustry)
                ?? throw new InvalidOperationException(
                    $"Secondary industry '{secondary.Value}' references an unknown primary industry.");

            dbContext.SecondaryIndustries.Add(new SecondaryIndustryEntity
            {
                PrimaryIndustry = primary,
                Value = secondary.Value,
                NormalizedValue = secondary.NormalizedValue,
                DisplayOrder = secondary.DisplayOrder,
                CreatedAt = now,
                CreatedBy = actorId,
                ModifiedAt = now,
                ModifiedBy = actorId,
            });
        }
    }

    private void AddCommissionBands(
        ValidatedSchemeReferenceSnapshot snapshot,
        string actorId,
        DateTimeOffset now)
    {
        foreach (var band in snapshot.CommissionBands)
        {
            dbContext.CommissionBands.Add(new CommissionBandEntity
            {
                CommissionScale = band.CommissionScale,
                NormalizedCommissionScale = band.NormalizedCommissionScale,
                Intermediary = band.Intermediary,
                NormalizedIntermediary = band.NormalizedIntermediary,
                BandNumber = band.BandNumber,
                Rate = band.Rate,
                Threshold = band.Threshold,
                CreatedAt = now,
                CreatedBy = actorId,
                ModifiedAt = now,
                ModifiedBy = actorId,
            });
        }
    }

    private static void ValidateRequest(
        string sourceChecksum,
        string actorId,
        string changeReason)
    {
        if (sourceChecksum is null
            || sourceChecksum.Length != Sha256HexLength
            || !sourceChecksum.All(IsLowerHexDigit))
        {
            throw new ArgumentException(
                "The source checksum must be a lowercase SHA-256 hex digest.",
                nameof(sourceChecksum));
        }

        ValidateText(actorId, MaxActorLength, nameof(actorId));
        ValidateText(changeReason, MaxChangeReasonLength, nameof(changeReason));
    }

    private static void ValidateText(string value, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value != value.Trim()
            || value.Length > maxLength)
        {
            throw new ArgumentException(
                $"Value must be trimmed, non-empty and at most {maxLength} characters.",
                parameterName);
        }
    }

    private static bool IsLowerHexDigit(char value) =>
        value is >= '0' and <= '9' or >= 'a' and <= 'f';

    private sealed record ImportAuditPayload(
        string SourceType,
        string SourceName,
        int SourceSchemaVersion,
        string SourceChecksum,
        int OptionCount,
        int DoerCheckerCount,
        int SecondaryIndustryCount,
        int CommissionBandCount);
}
