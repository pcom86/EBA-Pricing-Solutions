#nullable enable

namespace TenderTool.Domain.Schemes;

public sealed record SchemeDetails
{
    public string QuoteType { get; init; } = "New Business";

    public string QuoteGroup { get; init; } = string.Empty;

    public int QuoteNumber { get; init; } = 1;

    public string Doer { get; init; } = string.Empty;

    public string Checker { get; init; } = string.Empty;

    public string SchemeName { get; init; } = string.Empty;

    public DateOnly? EffectiveDateOfData { get; init; }

    public DateOnly? CalculationDate { get; init; }

    public DateOnly? CommencementDate { get; init; }

    public string Intermediary { get; init; } = "Broker";

    public string Broker { get; init; } = string.Empty;

    public string ClientManager { get; init; } = string.Empty;

    public string Branch { get; init; } = string.Empty;

    public bool IsAlexanderForbesScheme { get; init; }
}
