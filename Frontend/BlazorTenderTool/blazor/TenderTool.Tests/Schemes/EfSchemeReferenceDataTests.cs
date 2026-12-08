#nullable enable

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Schemes;
using TenderTool.Infrastructure.Schemes;
using TenderTool.Infrastructure.Schemes.Persistence;
using TenderTool.Infrastructure.Schemes.Persistence.Entities;

namespace TenderTool.Tests.Schemes;

public sealed class EfSchemeReferenceDataTests
{
    [Fact]
    public async Task GetOptionsReturnsActiveListsDatesAndLatestVersion()
    {
        await using var database = await TestDatabase.CreateAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        var options = await referenceData.GetOptionsAsync();

        Assert.Equal("New business", options.QuoteTypes.Single().Value);
        Assert.Equal("Group A", options.QuoteGroups.Single().Value);
        Assert.Equal(new[] { 1, 2 }, options.QuoteNumbers);
        Assert.Equal("Intermediary A", options.Intermediaries.Single().Value);
        Assert.Equal("Branch A", options.Branches.Single().Value);
        Assert.Equal("Scale A", options.CommissionScales.Single().Value);
        Assert.Equal("Monthly", options.PremiumFrequencies.Single().Value);
        Assert.Equal("Fee A", options.FeeStructures.Single().Value);
        Assert.Equal("Industry A", options.Industries.Single().Value);
        Assert.Equal("Region A", options.Regions.Single().Value);
        Assert.Equal("Salary A", options.SalaryDefinitions.Single().Value);
        Assert.Equal(new DateOnly(2020, 1, 2),
            options.EffectiveDataMinimumDate);
        Assert.Equal(new DateOnly(2021, 2, 3),
            options.CalculationMinimumDate);
        Assert.Equal(new DateOnly(2022, 3, 4),
            options.CommencementMinimumDate);
        Assert.Equal(2, options.Version.Version);
        Assert.Equal("publisher-2", options.Version.PublishedBy);
    }

    [Fact]
    public async Task GetOptionsFailsWhenSettingsAreMissing()
    {
        await using var database = await TestDatabase.CreateEmptyAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => referenceData.GetOptionsAsync());

        Assert.Equal(
            "Reference-data settings have not been initialized.",
            error.Message);
    }

    [Fact]
    public async Task GetOptionsFailsWhenPublishedVersionIsMissing()
    {
        await using var database = await TestDatabase.CreateEmptyAsync();
        database.Context.ReferenceDataSettings.Add(
            new ReferenceDataSettingsEntity
            {
                Id = ReferenceDataSettingsEntity.SingletonId,
                ModifiedAt = DateTimeOffset.UtcNow,
                ModifiedBy = "test-user",
            });
        await database.Context.SaveChangesAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => referenceData.GetOptionsAsync());

        Assert.Equal(
            "No published reference-data version is available.",
            error.Message);
    }

    [Fact]
    public async Task GetDoersFiltersActiveAssignmentsAndOrdersDeterministically()
    {
        await using var database = await TestDatabase.CreateAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        var doers = await referenceData.GetDoersAsync(
            "  new BUSINESS ");

        Assert.Equal(new[] { "Doer A", "Doer B" }, doers);
    }

    [Fact]
    public async Task GetCheckersReturnsOnlyMatchingActiveRole()
    {
        await using var database = await TestDatabase.CreateAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        var checkers = await referenceData.GetCheckersAsync("New Business");

        Assert.Equal(new[] { "Checker A" }, checkers);
    }

    [Fact]
    public async Task GetDoersReturnsEmptyWhenNoAssignmentMatches()
    {
        await using var database = await TestDatabase.CreateEmptyAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        Assert.Empty(await referenceData.GetDoersAsync("New Business"));
    }

    [Fact]
    public async Task GetCheckersReturnsEmptyWhenNoAssignmentMatches()
    {
        await using var database = await TestDatabase.CreateEmptyAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        Assert.Empty(await referenceData.GetCheckersAsync("New Business"));
    }

    [Fact]
    public async Task GetSecondaryIndustriesNormalizesParentAndFiltersInactiveRows()
    {
        await using var database = await TestDatabase.CreateAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        var industries = await referenceData.GetSecondaryIndustriesAsync(
            "  INDUSTRY A ");

        Assert.Equal(new[] { "Secondary A", "Secondary B" }, industries);
    }

    [Fact]
    public async Task GetSecondaryIndustriesReturnsEmptyWhenPrimaryDoesNotExist()
    {
        await using var database = await TestDatabase.CreateEmptyAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        var industries = await referenceData.GetSecondaryIndustriesAsync(
            "Industry A");

        Assert.Empty(industries);
    }

    [Fact]
    public async Task GetSecondaryIndustriesReturnsEmptyWhenNoActiveMappingsExist()
    {
        await using var database = await TestDatabase.CreateEmptyAsync();
        var now = DateTimeOffset.UtcNow;
        var primaryIndustry = new ReferenceOptionEntity
        {
            List = SchemeReferenceList.PrimaryIndustry,
            Value = "Industry A",
            NormalizedValue = "INDUSTRY A",
            DisplayOrder = 1,
            IsActive = true,
            CreatedAt = now,
            ModifiedAt = now,
            CreatedBy = "test-user",
            ModifiedBy = "test-user",
        };
        database.Context.ReferenceOptions.Add(primaryIndustry);
        await database.Context.SaveChangesAsync();

        database.Context.SecondaryIndustries.Add(
            new SecondaryIndustryEntity
            {
                PrimaryIndustryId = primaryIndustry.Id,
                Value = "Inactive secondary",
                NormalizedValue = "INACTIVE SECONDARY",
                DisplayOrder = 1,
                IsActive = false,
                CreatedAt = now,
                ModifiedAt = now,
                CreatedBy = "test-user",
                ModifiedBy = "test-user",
            });
        await database.Context.SaveChangesAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        var industries = await referenceData.GetSecondaryIndustriesAsync(
            "Industry A");

        Assert.Empty(industries);
    }

    [Fact]
    public async Task GetCommissionBandsUsesNormalizedLookupAndBandOrdering()
    {
        await using var database = await TestDatabase.CreateAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        var bands = await referenceData.GetCommissionBandsAsync(
            " scale a ",
            " INTERMEDIARY A ");

        Assert.Equal(new[] { 1, 2 }, bands.Select(value => value.BandNumber));
        Assert.All(bands, value => Assert.True(value.IsActive));
    }

    [Fact]
    public async Task GetCommissionBandsUsesNoCommissionWildcardIntermediary()
    {
        await using var database = await TestDatabase.CreateAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        var bands = await referenceData.GetCommissionBandsAsync(
            " no commission ",
            "any intermediary");

        Assert.Equal(new[] { 1, 2 }, bands.Select(value => value.BandNumber));
        Assert.All(bands, value => Assert.Equal("*", value.Intermediary));
    }

    [Fact]
    public async Task GetCommissionBandsReturnsEmptyWhenNoRowsMatch()
    {
        await using var database = await TestDatabase.CreateEmptyAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);

        var bands = await referenceData.GetCommissionBandsAsync(
            "Scale A",
            "Intermediary A");

        Assert.Empty(bands);
    }

    [Fact]
    public async Task GetOptionsHonorsCancellation()
    {
        await using var database = await TestDatabase.CreateAsync();
        var referenceData = new EfSchemeReferenceData(database.Context);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => referenceData.GetOptionsAsync(cancellation.Token));
    }

    private sealed class TestDatabase : IAsyncDisposable
    {
        private TestDatabase(
            SqliteConnection connection,
            ReferenceDataDbContext context)
        {
            Connection = connection;
            Context = context;
        }

        public SqliteConnection Connection { get; }

        public ReferenceDataDbContext Context { get; }

        public static async Task<TestDatabase> CreateAsync()
        {
            var database = await CreateEmptyAsync();
            var context = database.Context;

            var now = DateTimeOffset.UtcNow;
            var industryA = CreateOption(
                SchemeReferenceList.PrimaryIndustry,
                "Industry A",
                "INDUSTRY A",
                1,
                true,
                now);
            var inactiveIndustry = CreateOption(
                SchemeReferenceList.PrimaryIndustry,
                "Industry B",
                "INDUSTRY B",
                2,
                false,
                now);

            context.ReferenceOptions.AddRange(
                CreateOption(SchemeReferenceList.QuoteType,
                    "New business", "NEW BUSINESS", 1, true, now),
                CreateOption(SchemeReferenceList.QuoteType,
                    "Inactive type", "INACTIVE TYPE", 2, false, now),
                CreateOption(SchemeReferenceList.QuoteGroup,
                    "Group A", "GROUP A", 1, true, now),
                CreateOption(SchemeReferenceList.QuoteNumber,
                    "2", "2", 1, true, now),
                CreateOption(SchemeReferenceList.QuoteNumber,
                    "1", "1", 2, true, now),
                CreateOption(SchemeReferenceList.QuoteNumber,
                    "01", "01", 3, true, now),
                CreateOption(SchemeReferenceList.QuoteNumber,
                    "abc", "ABC", 4, true, now),
                CreateOption(SchemeReferenceList.QuoteNumber,
                    "0", "0", 5, true, now),
                CreateOption(SchemeReferenceList.QuoteNumber,
                    "7", "7", 6, true, now),
                CreateOption(SchemeReferenceList.QuoteNumber,
                    "2147483648", "2147483648", 7, true, now),
                CreateOption(SchemeReferenceList.QuoteNumber,
                    "3", "3", 8, false, now),
                CreateOption(SchemeReferenceList.Intermediary,
                    "Intermediary A", "INTERMEDIARY A", 1, true, now),
                CreateOption(SchemeReferenceList.Branch,
                    "Branch A", "BRANCH A", 1, true, now),
                CreateOption(SchemeReferenceList.CommissionScale,
                    "Scale A", "SCALE A", 1, true, now),
                CreateOption(SchemeReferenceList.PremiumFrequency,
                    "Monthly", "MONTHLY", 1, true, now),
                CreateOption(SchemeReferenceList.FeeStructure,
                    "Fee A", "FEE A", 1, true, now),
                industryA,
                inactiveIndustry,
                CreateOption(SchemeReferenceList.Region,
                    "Region A", "REGION A", 1, true, now),
                CreateOption(SchemeReferenceList.SalaryDefinition,
                    "Salary A", "SALARY A", 1, true, now));

            context.DoerCheckerAssignments.AddRange(
                CreateAssignment("Doer", "DOER", "New Business",
                    "NEW BUSINESS", "Doer B", "DOER B", 2, true, now),
                CreateAssignment("Doer", "DOER", "New Business",
                    "NEW BUSINESS", "Doer A", "DOER A", 1, true, now),
                CreateAssignment("Doer", "DOER", "New Business",
                    "NEW BUSINESS", "Inactive Doer", "INACTIVE DOER", 0,
                    false, now),
                CreateAssignment("Checker", "CHECKER", "New Business",
                    "NEW BUSINESS", "Checker A", "CHECKER A", 1, true, now),
                CreateAssignment("Checker", "CHECKER", "Review",
                    "REVIEW", "Other Checker", "OTHER CHECKER", 1,
                    true, now));

            context.SecondaryIndustries.AddRange(
                CreateSecondary(industryA, "Secondary B", "SECONDARY B",
                    2, true, now),
                CreateSecondary(industryA, "Secondary A", "SECONDARY A",
                    1, true, now),
                CreateSecondary(industryA, "Inactive Secondary",
                    "INACTIVE SECONDARY", 0, false, now),
                CreateSecondary(inactiveIndustry, "Inactive Parent Child",
                    "INACTIVE PARENT CHILD", 1, true, now));

            context.CommissionBands.AddRange(
                CreateCommissionBand("Scale A", "SCALE A",
                    "Intermediary A", "INTERMEDIARY A", 2, true, now),
                CreateCommissionBand("Scale A", "SCALE A",
                    "Intermediary A", "INTERMEDIARY A", 1, true, now),
                CreateCommissionBand("Scale A", "SCALE A",
                    "Intermediary A", "INTERMEDIARY A", 0, false, now),
                CreateCommissionBand("No Commission", "NO COMMISSION",
                    "*", "*", 2, true, now),
                CreateCommissionBand("No Commission", "NO COMMISSION",
                    "*", "*", 1, true, now),
                CreateCommissionBand("No Commission", "NO COMMISSION",
                    "*", "*", 0, false, now));

            context.ReferenceDataSettings.Add(
                new ReferenceDataSettingsEntity
                {
                    Id = ReferenceDataSettingsEntity.SingletonId,
                    EffectiveDataMinimumDate = new DateOnly(2020, 1, 2),
                    CalculationMinimumDate = new DateOnly(2021, 2, 3),
                    CommencementMinimumDate = new DateOnly(2022, 3, 4),
                    ModifiedAt = now,
                    ModifiedBy = "test-user",
                });
            context.ReferenceDataVersions.AddRange(
                new ReferenceDataVersionEntity
                {
                    Version = 1,
                    PublishedAt = now.AddDays(-1),
                    PublishedBy = "publisher-1",
                },
                new ReferenceDataVersionEntity
                {
                    Version = 2,
                    PublishedAt = now,
                    PublishedBy = "publisher-2",
                    ChangeReason = "Approved test version",
                });

            await context.SaveChangesAsync();
            return database;
        }

        public static async Task<TestDatabase> CreateEmptyAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var options = new DbContextOptionsBuilder<ReferenceDataDbContext>()
                .UseSqlite(connection)
                .Options;
            var context = new ReferenceDataDbContext(options);
            await context.Database.EnsureCreatedAsync();

            return new TestDatabase(connection, context);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await Connection.DisposeAsync();
        }

        private static ReferenceOptionEntity CreateOption(
            SchemeReferenceList list,
            string value,
            string normalizedValue,
            int displayOrder,
            bool isActive,
            DateTimeOffset now) =>
            new()
            {
                List = list,
                Value = value,
                NormalizedValue = normalizedValue,
                DisplayOrder = displayOrder,
                IsActive = isActive,
                CreatedAt = now,
                ModifiedAt = now,
                CreatedBy = "test-user",
                ModifiedBy = "test-user",
            };

        private static DoerCheckerAssignmentEntity CreateAssignment(
            string role,
            string normalizedRole,
            string quoteType,
            string normalizedQuoteType,
            string name,
            string normalizedName,
            int displayOrder,
            bool isActive,
            DateTimeOffset now) =>
            new()
            {
                Role = role,
                NormalizedRole = normalizedRole,
                QuoteType = quoteType,
                NormalizedQuoteType = normalizedQuoteType,
                Name = name,
                NormalizedName = normalizedName,
                DisplayOrder = displayOrder,
                IsActive = isActive,
                CreatedAt = now,
                ModifiedAt = now,
                CreatedBy = "test-user",
                ModifiedBy = "test-user",
            };

        private static SecondaryIndustryEntity CreateSecondary(
            ReferenceOptionEntity primaryIndustry,
            string value,
            string normalizedValue,
            int displayOrder,
            bool isActive,
            DateTimeOffset now) =>
            new()
            {
                PrimaryIndustryId = primaryIndustry.Id,
                Value = value,
                NormalizedValue = normalizedValue,
                DisplayOrder = displayOrder,
                IsActive = isActive,
                CreatedAt = now,
                ModifiedAt = now,
                CreatedBy = "test-user",
                ModifiedBy = "test-user",
            };

        private static CommissionBandEntity CreateCommissionBand(
            string commissionScale,
            string normalizedCommissionScale,
            string intermediary,
            string normalizedIntermediary,
            int bandNumber,
            bool isActive,
            DateTimeOffset now) =>
            new()
            {
                CommissionScale = commissionScale,
                NormalizedCommissionScale = normalizedCommissionScale,
                Intermediary = intermediary,
                NormalizedIntermediary = normalizedIntermediary,
                BandNumber = bandNumber,
                Rate = 0.05m,
                Threshold = 100000m,
                IsActive = isActive,
                CreatedAt = now,
                ModifiedAt = now,
                CreatedBy = "test-user",
                ModifiedBy = "test-user",
            };
    }
}