#nullable enable

namespace TenderTool.Domain.Schemes;

public sealed record Scheme
{
    public static Scheme Empty { get; } = new();

    public SchemeDetails Details { get; init; } = new();

    public CommissionSettings Commission { get; init; } = new();

    public FeeSettings Fees { get; init; } = new();

    public RatingSelections Rating { get; init; } = new();

    public Scheme Copy() => this with
    {
        Details = Details with { },
        Commission = Commission with { },
        Fees = Fees with { },
        Rating = Rating with { },
    };
}
