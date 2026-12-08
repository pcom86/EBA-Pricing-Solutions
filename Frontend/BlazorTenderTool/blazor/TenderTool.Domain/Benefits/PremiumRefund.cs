#nullable enable

namespace TenderTool.Domain.Benefits;

public sealed record PremiumRefund
{
    public bool Enabled { get; set; }
    public int? Period { get; set; } = 3;
    public string PremiumDefinition { get; set; } = "Gross Premium";
    public decimal? SharePct { get; set; } = 0.5m;
    public decimal? PctOfPremium { get; set; } = 0.85m;
    public string LossesCarriedForward { get; set; } = "Yes";
    public decimal? ProLoading { get; set; } = 0.03m;
    public Dictionary<string, bool> Applies { get; set; } =
        CreateDefaultApplicability();

    public bool AppliesTo(string? code) =>
        code is not null
        && Applies.TryGetValue(code, out var applies)
        && applies;

    private static Dictionary<string, bool> CreateDefaultApplicability()
    {
        var applies = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var product in PremiumRefundOptions.ProProducts)
        {
            applies.Add(product, false);
        }

        return applies;
    }
}
