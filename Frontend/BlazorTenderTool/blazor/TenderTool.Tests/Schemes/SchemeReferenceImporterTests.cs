#nullable enable

using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Schemes;
using TenderTool.Application.Schemes.Import;
using TenderTool.Infrastructure.Schemes.Import;
using TenderTool.Infrastructure.Schemes.Persistence.Entities;

namespace TenderTool.Tests.Schemes;

public sealed class SchemeReferenceImporterTests
{
    private const string Checksum =
        "d3d753b537f96b237ea88b1a1f89bab37d7b09f95398e097031157e60296ee28";

    private const string OtherChecksum =
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private const string Actor = "importer@test";
    private const string Reason = "Initial bootstrap";

    private const int ExpectedOptionCount = 15;

    [Fact]
    public async Task PublishesVersionOneWithProvenanceRowsSettingsAndAudit()
    {
        await using var database = await ReferenceDataTestDatabase.CreateAsync();
        var importer = new EfSchemeReferenceImporter(database.Context, TimeProvider.System);

        var result = await importer.ImportAsync(
            SchemeReferenceSnapshotFixture.CreateValidatedSnapshot(),
            Checksum,
            Actor,
            Reason);

        Assert.Equal(ReferenceDataImportOutcome.Published, result.Outcome);
        Assert.Equal(1, result.Version);

        var version = await database.Context.ReferenceDataVersions
            .AsNoTracking()
            .SingleAsync();
        Assert.Equal(1, version.Version);
        Assert.Equal(Checksum, version.SourceChecksum);
        Assert.Equal("LegacyParquet", version.SourceType);
        Assert.Equal("tender_tool_master_validations.xlsx", version.SourceName);
        Assert.Equal(1, version.SourceSchemaVersion);
        Assert.Equal(Actor, version.PublishedBy);
        Assert.Equal(Reason, version.ChangeReason);

        Assert.Equal(ExpectedOptionCount, await database.Context.ReferenceOptions.CountAsync());
        Assert.Equal(2, await database.Context.DoerCheckerAssignments.CountAsync());
        Assert.Equal(1, await database.Context.SecondaryIndustries.CountAsync());
        Assert.Equal(3, await database.Context.CommissionBands.CountAsync());

        var secondary = await database.Context.SecondaryIndustries
            .AsNoTracking()
            .Include(value => value.PrimaryIndustry)
            .SingleAsync();
        Assert.Equal("INDUSTRY A", secondary.PrimaryIndustry.NormalizedValue);

        var settings = await database.Context.ReferenceDataSettings
            .AsNoTracking()
            .SingleAsync();
        Assert.Equal(new DateOnly(2022, 1, 1), settings.EffectiveDataMinimumDate);

        var audit = await database.Context.ReferenceDataAudits
            .AsNoTracking()
            .SingleAsync();
        Assert.Equal("ReferenceDataVersion", audit.EntityType);
        Assert.Equal("Import", audit.Operation);
        Assert.Equal(Actor, audit.ActorId);
        Assert.Equal(Reason, audit.ChangeReason);
        Assert.Contains(Checksum, audit.AfterJson);
    }

    [Fact]
    public async Task SameChecksumAfterPublicationIsSuccessfulNoOp()
    {
        await using var database = await ReferenceDataTestDatabase.CreateAsync();
        var importer = new EfSchemeReferenceImporter(database.Context, TimeProvider.System);
        var snapshot = SchemeReferenceSnapshotFixture.CreateValidatedSnapshot();

        await importer.ImportAsync(snapshot, Checksum, Actor, Reason);
        var rowsBefore = await CountRowsAsync(database.Context);

        var rerun = await importer.ImportAsync(snapshot, Checksum, Actor, "Rerun");

        Assert.Equal(ReferenceDataImportOutcome.AlreadyPublished, rerun.Outcome);
        Assert.Equal(1, rerun.Version);
        Assert.Equal(rowsBefore, await CountRowsAsync(database.Context));
    }

    [Fact]
    public async Task DifferentChecksumAfterPublicationIsRejectedWithoutChanges()
    {
        await using var database = await ReferenceDataTestDatabase.CreateAsync();
        var importer = new EfSchemeReferenceImporter(database.Context, TimeProvider.System);
        var snapshot = SchemeReferenceSnapshotFixture.CreateValidatedSnapshot();

        await importer.ImportAsync(snapshot, Checksum, Actor, Reason);
        var rowsBefore = await CountRowsAsync(database.Context);

        await Assert.ThrowsAsync<ReferenceDataImportRejectedException>(
            () => importer.ImportAsync(snapshot, OtherChecksum, Actor, "Changed source"));

        Assert.Equal(rowsBefore, await CountRowsAsync(database.Context));
        Assert.Equal(1, await database.Context.ReferenceDataVersions.CountAsync());
    }

    [Fact]
    public async Task RowsWithoutPublishedVersionAreRejectedWithoutChanges()
    {
        await using var database = await ReferenceDataTestDatabase.CreateAsync();
        database.Context.ReferenceOptions.Add(new ReferenceOptionEntity
        {
            List = TenderTool.Application.Schemes.SchemeReferenceList.QuoteType,
            Value = "Legacy",
            NormalizedValue = "LEGACY",
            DisplayOrder = 1,
            CreatedBy = "seed",
            ModifiedBy = "seed",
        });
        await database.Context.SaveChangesAsync();
        var importer = new EfSchemeReferenceImporter(database.Context, TimeProvider.System);

        await Assert.ThrowsAsync<ReferenceDataImportRejectedException>(
            () => importer.ImportAsync(
                SchemeReferenceSnapshotFixture.CreateValidatedSnapshot(),
                Checksum,
                Actor,
                Reason));

        Assert.Equal(1, await database.Context.ReferenceOptions.CountAsync());
        Assert.Equal(0, await database.Context.ReferenceDataVersions.CountAsync());
        Assert.Equal(0, await database.Context.ReferenceDataSettings.CountAsync());
    }

    [Fact]
    public async Task FailureAfterWritesRollsBackRowsSettingsVersionAndAudit()
    {
        await using var database = await ReferenceDataTestDatabase.CreateAsync(
            new FailAfterWritesInterceptor());
        var importer = new EfSchemeReferenceImporter(database.Context, TimeProvider.System);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => importer.ImportAsync(
                SchemeReferenceSnapshotFixture.CreateValidatedSnapshot(),
                Checksum,
                Actor,
                Reason));

        Assert.Equal(0, await CountRowsAsync(database.Context));
        Assert.Equal(0, await database.Context.ReferenceDataVersions.CountAsync());
        Assert.Equal(0, await database.Context.ReferenceDataAudits.CountAsync());
    }

    [Fact]
    public async Task CancellationBeforeWritingLeavesNoRows()
    {
        await using var database = await ReferenceDataTestDatabase.CreateAsync();
        var importer = new EfSchemeReferenceImporter(database.Context, TimeProvider.System);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => importer.ImportAsync(
                SchemeReferenceSnapshotFixture.CreateValidatedSnapshot(),
                Checksum,
                Actor,
                Reason,
                cancellation.Token));

        Assert.Equal(0, await CountRowsAsync(database.Context));
        Assert.Equal(0, await database.Context.ReferenceDataVersions.CountAsync());
    }

    [Theory]
    [InlineData("D3D753B537F96B237EA88B1A1F89BAB37D7B09F95398E097031157E60296EE28", Actor, Reason)]
    [InlineData("abc", Actor, Reason)]
    [InlineData(Checksum, "", Reason)]
    [InlineData(Checksum, " importer@test", Reason)]
    [InlineData(Checksum, Actor, "")]
    public async Task MalformedRequestIsRejectedBeforeAnyWrite(
        string checksum,
        string actorId,
        string changeReason)
    {
        await using var database = await ReferenceDataTestDatabase.CreateAsync();
        var importer = new EfSchemeReferenceImporter(database.Context, TimeProvider.System);

        await Assert.ThrowsAsync<ArgumentException>(
            () => importer.ImportAsync(
                SchemeReferenceSnapshotFixture.CreateValidatedSnapshot(),
                checksum,
                actorId,
                changeReason));

        Assert.Equal(0, await CountRowsAsync(database.Context));
    }

    private static async Task<int> CountRowsAsync(
        TenderTool.Infrastructure.Schemes.Persistence.ReferenceDataDbContext context) =>
        await context.ReferenceOptions.CountAsync()
        + await context.DoerCheckerAssignments.CountAsync()
        + await context.SecondaryIndustries.CountAsync()
        + await context.CommissionBands.CountAsync()
        + await context.ReferenceDataSettings.CountAsync()
        + await context.ReferenceDataVersions.CountAsync()
        + await context.ReferenceDataAudits.CountAsync();
}
