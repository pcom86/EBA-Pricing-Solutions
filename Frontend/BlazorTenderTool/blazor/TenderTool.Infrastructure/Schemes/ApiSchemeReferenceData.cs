#nullable enable

using TenderTool.Application.Schemes;
using TenderTool.Application.Schemes.Import;
using TenderTool.Infrastructure.PricingApi;

namespace TenderTool.Infrastructure.Schemes;

public sealed class ApiSchemeReferenceData(IPricingApiClient api)
    : ISchemeReferenceData
{
    public async Task<SchemeReferenceOptions> GetOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        var options = await api.GetSchemeReferenceOptionsAsync(cancellationToken)
            .ConfigureAwait(false);
        return new SchemeReferenceOptions(
            MapOptions(options.QuoteTypes),
            MapOptions(options.QuoteGroups),
            options.QuoteNumbers,
            MapOptions(options.Intermediaries),
            MapOptions(options.Branches),
            MapOptions(options.CommissionScales),
            MapOptions(options.PremiumFrequencies),
            MapOptions(options.FeeStructures),
            MapOptions(options.Industries),
            MapOptions(options.Regions),
            MapOptions(options.SalaryDefinitions),
            options.EffectiveDataMinimumDate,
            options.CalculationMinimumDate,
            options.CommencementMinimumDate,
            new ReferenceDataVersion(
                options.Version.Version,
                options.Version.PublishedAt,
                options.Version.PublishedBy,
                options.Version.ChangeReason));
    }

    public Task<IReadOnlyList<string>> GetDoersAsync(
        string quoteType,
        CancellationToken cancellationToken = default) =>
        api.GetSchemeReferenceAssignmentsAsync(
            "DOER", quoteType, cancellationToken);

    public Task<IReadOnlyList<string>> GetCheckersAsync(
        string quoteType,
        CancellationToken cancellationToken = default) =>
        api.GetSchemeReferenceAssignmentsAsync(
            "CHECKER", quoteType, cancellationToken);

    public Task<IReadOnlyList<string>> GetSecondaryIndustriesAsync(
        string primaryIndustry,
        CancellationToken cancellationToken = default) =>
        api.GetSchemeSecondaryIndustriesAsync(primaryIndustry, cancellationToken);

    public async Task<IReadOnlyList<CommissionBand>> GetCommissionBandsAsync(
        string commissionScale,
        string intermediary,
        CancellationToken cancellationToken = default)
    {
        var bands = await api.GetSchemeCommissionBandsAsync(
                commissionScale, intermediary, cancellationToken)
            .ConfigureAwait(false);
        return bands.Select(band => new CommissionBand(
            band.Id,
            band.CommissionScale,
            band.Intermediary,
            band.BandNumber,
            band.Rate,
            band.Threshold,
            band.IsActive,
            band.ConcurrencyToken)).ToArray();
    }

    private static IReadOnlyList<ReferenceOption> MapOptions(
        IEnumerable<SchemeReferenceOptionResponse> options) =>
        options.Select(option => new ReferenceOption(
            option.Id,
            option.List,
            option.Value,
            option.DisplayOrder,
            option.IsActive,
            option.ConcurrencyToken)).ToArray();
}

public sealed class ApiSchemeReferenceImporter(IPricingApiClient api)
    : ISchemeReferenceImporter
{
    public async Task<ReferenceDataImportResult> ImportAsync(
        ValidatedSchemeReferenceSnapshot snapshot,
        string sourceChecksum,
        string actorId,
        string changeReason,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        SchemeReferenceImportResponse response;
        try
        {
            response = await api.ImportSchemeReferenceSnapshotAsync(
                    new SchemeReferenceImportRequest(
                        snapshot, sourceChecksum, actorId, changeReason),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (PricingApiException exception)
            when (exception.Code == "REFERENCE_IMPORT_REJECTED")
        {
            throw new ReferenceDataImportRejectedException(exception.Message);
        }

        if (!Enum.TryParse<ReferenceDataImportOutcome>(
                response.Outcome, ignoreCase: false, out var outcome)
            || !Enum.IsDefined(outcome)
            || response.Version < 1
            || !string.Equals(
                response.SourceChecksum,
                sourceChecksum,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The pricing API returned an invalid reference import result.");
        }

        return new ReferenceDataImportResult(
            outcome, response.Version, response.SourceChecksum);
    }
}
