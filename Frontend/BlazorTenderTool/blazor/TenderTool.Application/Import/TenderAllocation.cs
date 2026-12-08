#nullable enable

using TenderTool.Domain.Products;
using TenderTool.Domain.Quotes;
using System.Numerics;

namespace TenderTool.Application.Import;

public sealed record TenderAllocation
{
    public required string Code { get; init; }

    public required string? Variant { get; init; }

    public required string CategoryName { get; init; }

    public required IReadOnlyList<BigInteger> QuoteIds { get; init; }

    public required IReadOnlyDictionary<string, ProductFieldValue?> Fields { get; init; }

    public required IProductCategoryData Benefit { get; init; }

    public required IBenefitValue? Detail { get; init; }
}
