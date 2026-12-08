#nullable enable

namespace TenderTool.Infrastructure.Products;

public sealed record LocalProductReferenceFiles
{
    public required string Fields { get; init; }
    public required string DetailFields { get; init; }
    public required string Dropdowns { get; init; }
    public required string KeyedCaps { get; init; }
    public required string CrossFieldRules { get; init; }
    public required string Defaults { get; init; }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Fields) || string.IsNullOrWhiteSpace(DetailFields)
            || string.IsNullOrWhiteSpace(Dropdowns) || string.IsNullOrWhiteSpace(KeyedCaps)
            || string.IsNullOrWhiteSpace(CrossFieldRules) || string.IsNullOrWhiteSpace(Defaults))
        {
            throw new ArgumentException("All six local product-reference file paths are required.");
        }
    }
}
