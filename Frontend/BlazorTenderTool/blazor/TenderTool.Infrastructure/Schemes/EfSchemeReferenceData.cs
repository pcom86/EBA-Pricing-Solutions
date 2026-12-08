#nullable enable

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Schemes;
using TenderTool.Domain.Quotes;
using TenderTool.Infrastructure.Schemes.Persistence;
using TenderTool.Infrastructure.Schemes.Persistence.Entities;

namespace TenderTool.Infrastructure.Schemes;

public sealed class EfSchemeReferenceData(
    ReferenceDataDbContext dbContext)
    : ISchemeReferenceData
{
    private const string DoerRole = "DOER";
    private const string CheckerRole = "CHECKER";
    private const string NoCommissionScale = "NO COMMISSION";
    private const string WildcardIntermediary = "*";

    public async Task<SchemeReferenceOptions> GetOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        var options = await dbContext.ReferenceOptions
            .AsNoTracking()
            .Where(option => option.IsActive)
            .OrderBy(option => option.List)
            .ThenBy(option => option.DisplayOrder)
            .ThenBy(option => option.NormalizedValue)
            .ThenBy(option => option.Id)
            .ToListAsync(cancellationToken);

        var settings = await dbContext.ReferenceDataSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(
                value => value.Id ==
                    ReferenceDataSettingsEntity.SingletonId,
                cancellationToken)
            ?? throw new InvalidOperationException(
                "Reference-data settings have not been initialized.");

        var version = await dbContext.ReferenceDataVersions
            .AsNoTracking()
            .OrderByDescending(value => value.Version)
            .ThenByDescending(value => value.Id)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException(
                "No published reference-data version is available.");

        return new SchemeReferenceOptions(
            MapOptions(options, SchemeReferenceList.QuoteType),
            MapOptions(options, SchemeReferenceList.QuoteGroup),
            MapQuoteNumbers(options),
            MapOptions(options, SchemeReferenceList.Intermediary),
            MapOptions(options, SchemeReferenceList.Branch),
            MapOptions(options, SchemeReferenceList.CommissionScale),
            MapOptions(options, SchemeReferenceList.PremiumFrequency),
            MapOptions(options, SchemeReferenceList.FeeStructure),
            MapOptions(options, SchemeReferenceList.PrimaryIndustry),
            MapOptions(options, SchemeReferenceList.Region),
            MapOptions(options, SchemeReferenceList.SalaryDefinition),
            settings.EffectiveDataMinimumDate,
            settings.CalculationMinimumDate,
            settings.CommencementMinimumDate,
            new ReferenceDataVersion(
                version.Version,
                version.PublishedAt,
                version.PublishedBy,
                version.ChangeReason));
    }

    public Task<IReadOnlyList<string>> GetDoersAsync(
        string quoteType,
        CancellationToken cancellationToken = default) =>
        GetAssignmentsAsync(
            DoerRole,
            quoteType,
            cancellationToken);

    public Task<IReadOnlyList<string>> GetCheckersAsync(
        string quoteType,
        CancellationToken cancellationToken = default) =>
        GetAssignmentsAsync(
            CheckerRole,
            quoteType,
            cancellationToken);

    public async Task<IReadOnlyList<string>>
        GetSecondaryIndustriesAsync(
            string primaryIndustry,
            CancellationToken cancellationToken = default)
    {
        var normalizedPrimaryIndustry =
            Normalize(primaryIndustry);

        return await dbContext.SecondaryIndustries
            .AsNoTracking()
            .Where(value =>
                value.IsActive
                && value.PrimaryIndustry.IsActive
                && value.PrimaryIndustry.NormalizedValue ==
                    normalizedPrimaryIndustry)
            .OrderBy(value => value.DisplayOrder)
            .ThenBy(value => value.NormalizedValue)
            .ThenBy(value => value.Id)
            .Select(value => value.Value)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CommissionBand>>
        GetCommissionBandsAsync(
            string commissionScale,
            string intermediary,
            CancellationToken cancellationToken = default)
    {
        var normalizedCommissionScale = Normalize(commissionScale);
        var normalizedIntermediary =
            normalizedCommissionScale == NoCommissionScale
                ? WildcardIntermediary
                : Normalize(intermediary);

        return await dbContext.CommissionBands
            .AsNoTracking()
            .Where(value =>
                value.IsActive
                && value.NormalizedCommissionScale ==
                    normalizedCommissionScale
                && value.NormalizedIntermediary ==
                    normalizedIntermediary)
            .OrderBy(value => value.BandNumber)
            .ThenBy(value => value.Id)
            .Select(value => new CommissionBand(
                value.Id,
                value.CommissionScale,
                value.Intermediary,
                value.BandNumber,
                value.Rate,
                value.Threshold,
                value.IsActive,
                value.ConcurrencyToken))
            .ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<string>> GetAssignmentsAsync(
        string role,
        string quoteType,
        CancellationToken cancellationToken)
    {
        var normalizedRole = Normalize(role);
        var normalizedQuoteType = Normalize(quoteType);

        return await dbContext.DoerCheckerAssignments
            .AsNoTracking()
            .Where(value =>
                value.IsActive
                && value.NormalizedRole == normalizedRole
                && value.NormalizedQuoteType == normalizedQuoteType)
            .OrderBy(value => value.DisplayOrder)
            .ThenBy(value => value.NormalizedName)
            .ThenBy(value => value.Id)
            .Select(value => value.Name)
            .ToListAsync(cancellationToken);
    }

    private static IReadOnlyList<ReferenceOption> MapOptions(
        IEnumerable<ReferenceOptionEntity> options,
        SchemeReferenceList list) =>
        options
            .Where(option => option.List == list)
            .Select(option => new ReferenceOption(
                option.Id,
                option.List,
                option.Value,
                option.DisplayOrder,
                option.IsActive,
                option.ConcurrencyToken))
            .ToArray();

    private static IReadOnlyList<int> MapQuoteNumbers(
        IEnumerable<ReferenceOptionEntity> options) =>
        options
            .Where(option =>
                option.List == SchemeReferenceList.QuoteNumber)
            .Select(option => int.TryParse(
                    option.Value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var quoteNumber)
                ? quoteNumber
                : (int?)null)
            .Where(quoteNumber =>
                quoteNumber is >= 1
                    and <= TenderState.MaxQuotes)
            .Select(quoteNumber => quoteNumber!.Value)
            .Distinct()
            .OrderBy(quoteNumber => quoteNumber)
            .ToArray();

    private static string Normalize(string value) =>
        ReferenceDataText.Normalize(value);
}