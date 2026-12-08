#nullable enable

using System;
using System.Collections.Generic;

namespace TenderTool.Domain.Products;

public sealed record ProductVariantTile
{
    public ProductFieldValue? LsdbType { get; init; }
    public ProductFieldValue? CiType { get; init; }
    public ProductFieldValue? Variant { get; init; }
    public IReadOnlyDictionary<string, ProductFieldValue?> Fields { get; init; } =
        new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal);
    public ProductFieldValue? Product { get; init; }
}
