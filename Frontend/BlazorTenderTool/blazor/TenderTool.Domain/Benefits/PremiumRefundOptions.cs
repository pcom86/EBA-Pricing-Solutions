#nullable enable

namespace TenderTool.Domain.Benefits;

public static class PremiumRefundOptions
{
    public static IReadOnlyList<string> ProProducts { get; } =
        Array.AsReadOnly(["GLA", "LSDB", "CI", "GIP", "FC", "TIP"]);

    public static IReadOnlyList<string> PremiumDefinitions { get; } =
        Array.AsReadOnly([
            "Gross Premium",
            "Gross Premium Less CO and Cost of PRO"
        ]);

    public static IReadOnlyList<string> YesNo { get; } =
        Array.AsReadOnly(["Yes", "No"]);
}
