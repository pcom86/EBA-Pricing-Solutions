#nullable enable

using System;
using System.Collections.Generic;
using TenderTool.Domain.Rules;

namespace TenderTool.Domain.Products;

public sealed record AccidentalDisabilityTile
{
    public ProductFieldValue? CategoryName { get; init; }

    public IReadOnlyDictionary<string, ProductFieldValue?>? Fields { get; init; } =
        new Dictionary<string, ProductFieldValue?>(StringComparer.Ordinal);
}
