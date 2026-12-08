#nullable enable

namespace TenderTool.Application.Schemes;

public interface ISchemeReferenceData
{
    Task<SchemeReferenceOptions> GetOptionsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetDoersAsync(
        string quoteType,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetCheckersAsync(
        string quoteType,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>>
        GetSecondaryIndustriesAsync(
            string primaryIndustry,
            CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CommissionBand>>
        GetCommissionBandsAsync(
            string commissionScale,
            string intermediary,
            CancellationToken cancellationToken = default);
}
