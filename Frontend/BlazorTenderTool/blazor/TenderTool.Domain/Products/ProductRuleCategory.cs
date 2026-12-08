#nullable enable

using System;
using System.Collections.Generic;

namespace TenderTool.Domain.Products;

public sealed class ProductRuleCategory : IProductRuleCategory
{
    private readonly Dictionary<string, ProductFieldValue?> _fields =
        new(StringComparer.Ordinal);

    public bool HasVariantField { get; init; }
    public string? Variant { get; set; }

    public bool HasField(string key) => _fields.ContainsKey(key);

    public void SetFieldValue(string key, ProductFieldValue? value) =>
        _fields[key] = value;

    public bool TryGetFieldValue(string key, out ProductFieldValue? value) =>
        _fields.TryGetValue(key, out value);
}
