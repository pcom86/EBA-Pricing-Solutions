#nullable enable

using TenderTool.Application.Schemes;

namespace TenderTool.Tests.Schemes;

public sealed class SchemeEditorReferenceData : ISchemeReferenceData
{
    public SchemeReferenceOptions Reference { get; } = new(
        [], [], [2, 1], [], [], [], [], [], [], [], [],
        new DateOnly(2020, 1, 2), new DateOnly(2021, 2, 3), new DateOnly(2022, 3, 4),
        new ReferenceDataVersion(7, DateTimeOffset.UnixEpoch, "test publisher", "fixture"));

    public IReadOnlyList<CommissionBand> Bands { get; } =
    [
        new(Guid.NewGuid(), "Test scale", "Test intermediary", 1, 0.075m, 123456m, true, "one"),
        new(Guid.NewGuid(), "Test scale", "Test intermediary", 2, 0.025m, null, true, "two")
    ];

    public List<string> Calls { get; } = [];

    public List<CancellationToken> Tokens { get; } = [];

    public Func<string, CancellationToken, Task<IReadOnlyList<string>>>? ReadDoers { get; set; }

    public Task<SchemeReferenceOptions> GetOptionsAsync(CancellationToken cancellationToken = default) =>
        Read("options", Reference, cancellationToken);

    public Task<IReadOnlyList<string>> GetDoersAsync(
        string quoteType, CancellationToken cancellationToken = default)
    {
        if (ReadDoers is not null)
        {
            return ReadDoers(quoteType, cancellationToken);
        }

        IReadOnlyList<string> values = quoteType == "Other"
            ? ["Shared", "Other doer"] : ["Shared", "Initial doer"];
        return Read("doers:" + quoteType, values, cancellationToken);
    }

    public Task<IReadOnlyList<string>> GetCheckersAsync(
        string quoteType, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> values = quoteType == "Other"
            ? ["Shared checker", "Other checker"] : ["Shared checker", "Initial checker"];
        return Read("checkers:" + quoteType, values, cancellationToken);
    }

    public Task<IReadOnlyList<string>> GetSecondaryIndustriesAsync(
        string primaryIndustry, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> values = primaryIndustry == "Other industry"
            ? ["Shared secondary", "Other secondary"] : ["Shared secondary", "Initial secondary"];
        return Read("secondary:" + primaryIndustry, values, cancellationToken);
    }

    public Task<IReadOnlyList<CommissionBand>> GetCommissionBandsAsync(
        string commissionScale, string intermediary, CancellationToken cancellationToken = default) =>
        Read("bands:" + commissionScale + ":" + intermediary, Bands, cancellationToken);

    private Task<T> Read<T>(string call, T value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Add(call);
        Tokens.Add(cancellationToken);
        return Task.FromResult(value);
    }
}
