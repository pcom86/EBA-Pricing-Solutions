#nullable enable

using System;
using System.Collections.Generic;

namespace TenderTool.Domain.Products;

public sealed record TerminalIllnessTile
{
    public bool HasCategoryName { get; init; }
    public ProductFieldValue? CategoryName { get; init; }
    public IReadOnlyDictionary<string, ProductFieldValue?> Fields { get; init; } =
        new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal);
}
